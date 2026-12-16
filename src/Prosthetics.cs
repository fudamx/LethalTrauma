using System;

namespace LethalTrauma;

internal enum Prosthesis : byte { None, Basic, Bionic }

internal sealed partial class TraumaState
{
    internal int OpenStumps {get;private set;}
    internal byte ExamSockets;
    // On the wire only, 3 marks an actively bleeding stump.
    internal byte SocketStatus
    {
        get
        {
            byte value=Prosthetics;
            for(int i=0;i<4;i++)
                if((OpenStumps&(1<<i))!=0 && Fitted((Limb)i)==Prosthesis.None)
                    value|=(byte)(3<<(2*i));
            return value;
        }
    }
    internal static bool Attaching(Care c)=>c==Care.Prosthetic || c==Care.Bionic;
    internal static int Socket(byte status,int i)=>(status>>(i*2))&3;
    internal static bool CanFit(Report state,byte status,Site site)=>
        (uint)site<12 && (state&Flag((Limb)((int)site/3)))!=0 && Socket(status,(int)site/3)==0;
    internal static Report Covered(byte status)
    {
        Report mask=0;
        for(int i=0;i<4;i++) if(Socket(status,i) is 1 or 2) mask|=Flag((Limb)i);
        return mask;
    }
    internal static string Devices(byte status)
    {
        string text="";
        for(int i=0;i<4;i++)
        {
            int type=Socket(status,i);
            if(type!=1 && type!=2) continue;
            if(text!="") text+=" ";
            text+=(i==0?"LL":i==1?"RL":i==2?"LA":"RA")+(type==1?" BASIC":" BIONIC");
        }
        return text;
    }

    // Two bits per limb, in the unused high byte of the existing pose.
    internal byte Prosthetics { get; private set; }
    internal Prosthesis Fitted(Limb limb) => (uint)limb<4
        ? (Prosthesis)((Prosthetics>>(2*(int)limb))&3) : Prosthesis.None;

    internal bool Fit(Limb limb, Prosthesis kind)
    {
        if ((uint)limb>=4 || (uint)kind>2 || Terminal || Lost(limb)==0 || Fitted(limb)==kind)
            return false;
        int shift=2*(int)limb;
        Prosthetics=(byte)((Prosthetics & ~(3<<shift)) | ((int)kind<<shift));
        Cancel();
        if(limb<=Limb.RightLeg)
        {
            Prone=false;
            Motor.Reset();
        }
        return true;
    }

    // Bleeding and blackout duration count anatomical loss even after fitting.
    int Amputations=>Lost(Limb.LeftArm)+Lost(Limb.RightArm)+Lost(Limb.LeftLeg)+Lost(Limb.RightLeg);
    int Unsupported(Limb limb)=>Fitted(limb)==Prosthesis.None?Lost(limb):0;
    internal static bool MetalStep(byte fittings,bool left)=>
        ((fittings>>(left?0:2))&3)==(int)Prosthesis.Basic;
    internal bool BasicLeg=>Fitted(Limb.LeftLeg)==Prosthesis.Basic || Fitted(Limb.RightLeg)==Prosthesis.Basic;
    int BasicArms=>(Fitted(Limb.LeftArm)==Prosthesis.Basic?1:0)+(Fitted(Limb.RightArm)==Prosthesis.Basic?1:0);
    internal int SlotPenalty=>2*LostArms+BasicArms;
    internal bool RestrictedHands=>Arms!=0 || BasicArms!=0;
    internal static float UseFactor(byte fittings)=>
        ((fittings>>4)&3)==1 || (fittings>>6)==1 ? 1.15f : 1f;
    internal float UseTime=>UseFactor(Prosthetics);
    internal bool CanJump=>CanRun && !BasicLeg;

    internal void NextDay()
    {
        var kit=Kit;
        Reset();
        Equip(kit);
    }
}
