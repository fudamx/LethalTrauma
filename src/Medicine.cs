namespace LethalTrauma;

internal static class Medicine
{
    internal static bool InRange(float squared)=>squared>=0 && squared<=2.2f*2.2f;

    // Status.Peer is unused for addressing. The bottom three bits advertise a bag slot.
    // The following bits describe the wound, dressing sites and current gesture.
    internal static ulong Pose(TraumaState body)=>
        ((ulong)(body.Wound==Site.None?0:1+(int)body.Wound)<<3) |
        ((ulong)body.Dressings<<8) | ((ulong)body.Compression<<28) |
        ((ulong)body.Treatment<<48) | (body.SelfCare?1UL<<53:0) | ((ulong)body.SocketStatus<<56);
    internal static Site Wound(ulong pose)=>Decode((int)((pose>>3)&31));
    internal static Site Decode(int code)=>code>0 && code<=(int)Site.None?(Site)(code-1):Site.None;
    internal static int Dressings(ulong pose)=>(int)((pose>>8)&0xfffff);
    internal static int Pressure(ulong pose)=>(int)((pose>>28)&0xfffff);
    internal static Care Gesture(ulong pose)=>(Care)((pose>>48)&31);
    internal static bool Self(ulong pose)=>(pose&(1UL<<53))!=0;

    internal static float Unpack(float progress)
    {
        float t=System.Math.Clamp(progress*4,0,1);
        return t*t*(3-2*t);
    }

    internal static bool InjectionSite(Site s)=>s is Site.Chest or Site.Abdomen or Site.Pelvis or Site.Lung ||
        s>=Site.LeftShoulder && s<=Site.RightHand;
    internal static bool Targets(Care care,Site aimed,Site wound)
    {
        if(TraumaState.Attaching(care)) return (uint)aimed<12;
        if(aimed==Site.None) return true;
        if(care==Care.Epinephrine) return InjectionSite(aimed);
        if(TraumaState.Specific(care)) return (int)aimed/3==(int)TraumaState.Area(care);
        if(care!=Care.Pressure && care!=Care.Bandage || wound==Site.None) return true;
        if((int)wound<12) return (int)aimed/3==(int)wound/3;
        return (int)aimed>=12;
    }

    internal static Care Splint(Report state,Site aimed)
    {
        if((int)aimed<12) return Care.LeftLeg+(int)aimed/3;
        return TraumaState.Exact((state&Report.Leg)!=0?Care.Leg:Care.Arm,state);
    }

    internal static string Readout(Supply device,int data,Report state,Anatomy chart,byte sockets=0)
    {
        if(data==0 || (state&Report.Active)==0) return "NO SIGNAL";
        string text=$"{data&255} BPM    SpO2 {(data>>22)&127}%";
        if(device!=Supply.Scanner) return text;
        if(TraumaState.DoseStage(data)>0) text+="\n"+TraumaState.Warning(data);
        text+=$"\nBLOOD {(data>>8)&127}%    PAIN {(data>>15)&127}%";
        string devices=TraumaState.Devices(sockets);
        if(devices!="") text+="\n"+devices;
        string issues=(state&Report.Internal)!=0?"INTERNAL ": "";
        if((state&Report.Blood)!=0) issues+=(state&Report.Heavy)!=0?"HEAVY BLEED ":"BLEED ";
        for(int i=0;i<4;i++)
        {
            var limb=(Limb)i;
            string side=i==0?"LL":i==1?"RL":i==2?"LA":"RA";
            if((state&TraumaState.Flag(limb))!=0) issues+=side+" LOST ";
            else if((state&TraumaState.FractureBit(limb))!=0) issues+=side+" FX ";
            else if((state&TraumaState.SupportBit(limb))!=0) issues+=side+" SPL ";
        }
        issues+=RegionalInjuries.Summary(state);
        if(issues.Length==0 && chart.Any)
            for(int i=0;i<(int)Site.None;i++)
                if(chart[(Site)i]!=0) {issues=Anatomy.Name((Site)i)+" "+Anatomy.Label(chart[(Site)i]);break;}
        return text+"\n"+(issues.Length==0?"STABLE":issues.TrimEnd());
    }
}
