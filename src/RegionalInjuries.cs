using System;
namespace LethalTrauma;

internal static class RegionalInjuries
{
    internal const Report Mask=Report.Concussion|Report.Ribs|Report.Lung|Report.Pelvis|Report.Internal;
    internal static Report FromDamage(CauseOfDeath cause,bool fall,Limb? area,int loss)
    {
        if(loss<20) return 0;
        if(area.HasValue) return area==Limb.Head?Report.Concussion:0;
        if(fall || cause==CauseOfDeath.Gravity)
            return loss>=55?Report.Pelvis|Report.Concussion:loss>=35?Report.Pelvis:0;
        return cause switch
        {
            CauseOfDeath.Blast => Report.Concussion | (loss>=35?Report.Ribs:0) | (loss>=55?Report.Lung:0),
            CauseOfDeath.Crushing => Report.Ribs | (loss>=40?Report.Internal:0),
            CauseOfDeath.Bludgeoning or CauseOfDeath.Inertia or CauseOfDeath.Kicking =>
                loss>=35?Report.Concussion|Report.Ribs:Report.Ribs,
            CauseOfDeath.Stabbing or CauseOfDeath.Mauling or CauseOfDeath.Gunshots =>
                loss>=45?Report.Lung|Report.Internal:loss>=30?Report.Lung:0,
            _ => 0
        };
    }

    internal static string Summary(Report injuries)
    {
        string result="";
        void Add(Report flag,string name)
        {
            if((injuries&flag)!=0) result+=(result.Length==0?"":" / ")+name;
        }
        Add(Report.Concussion,"Concussion");
        Add(Report.Ribs,"Ribs");
        Add(Report.Lung,"Lung");
        Add(Report.Pelvis,"Pelvis");
        return result;
    }
}
