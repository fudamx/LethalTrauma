using System;

namespace LethalTrauma;

[Flags]
internal enum Predator { Barber=1, Thumper=2, Dog=4 }

internal sealed partial class TraumaState
{
    internal float Web,WebGrace,StrikeGrace,Escape;
    internal Predator Survived;
    internal static bool Vulnerable(Report report,int hp)=>
        hp<=20 || (report&(Report.Down|Report.Heavy|Report.LostLegs|Report.Head))!=0 ||
        ((report&Report.Prone)!=0 && (report&Report.Loss)!=0);
    internal bool Wrap(int seconds,bool injured=false)
    {
        if(Web>0 || WebGrace>0) return true;
        if(!Crawling && Legs==0 && !Life.Down && Bleeding==0 && LostArms==0 && Blood>.8f && !injured) return false;
        Cancel();
        Web=Math.Clamp(seconds,15,25);
        return true;
    }
    internal void FreeWeb()
    {
        if(Web<=0) return;
        Web=0;
        WebGrace=4;
    }
    internal void AdvanceThreats(float dt)
    {
        Escape=Math.Max(0,Escape-dt);
        StrikeGrace=Math.Max(0,StrikeGrace-dt);
        WebGrace=Math.Max(0,WebGrace-dt);
        if(Web>0 && Web<=dt) FreeWeb();
        else if(Web>0) Web-=dt;
        Life.Haunt=Math.Max(0,Life.Haunt-dt);
        Life.Glitch=Math.Max(0,Life.Glitch-dt*2);
    }
    internal bool CanSurvive(Predator kind)=>!Terminal && (Survived&kind)==0 && LostArms+LostLegs<4;
}

internal sealed partial class Vitals
{
    internal bool Obstructed;
    internal float Haunt,Glitch;
    internal void Apparition()
    {
        Fright(.45f);
        Haunt=7;
        Glitch=1;
    }
    internal void Stagger()
    {
        HeadImpact(65,false,false,true);
        if(Down) return;
        InterruptBreath();
        Cause=Blackout.Hit;
        TimeLeft=1.35f;
    }
}
