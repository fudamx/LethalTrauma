using System;
using UnityEngine;

namespace LethalTrauma;

internal enum CheckZone { Touch, Chest, Mask }
internal enum RescueAction { Inspect, Fold, Admit, Restock, Bed, Leave }
internal static class Examination
{
    internal static CheckZone Zone(Site s)=>s switch {
        Site.Chest or Site.Lung=>CheckZone.Chest,
        Site.Head or Site.Neck or Site.Eye or Site.Ear=>CheckZone.Mask,
        _=>CheckZone.Touch };
    internal static bool Pain(Site s,Anatomy a,Report r)=>
        a[s]>=Lesion.Dislocation || ((uint)s<12 && (r&TraumaState.FractureBit((Limb)((int)s/3)))!=0);
    internal static bool Wet(Site s,Site wound,Report r)=>(r&Report.Blood)!=0 &&
        (s==wound || wound==Site.None || ((uint)s<12 && (int)s/3==(int)wound/3));
    internal static float Strength(int reading)=>Math.Clamp(((reading>>8)&127)/100f,0,1);
}

internal sealed partial class Vitals
{
    internal void SupportAir(float seconds)
    {
        SpO2=Math.Min(1,SpO2+seconds*.07f);
        LungAir=Math.Min(1,LungAir+seconds*.14f);
        CO2=Math.Max(0,CO2-seconds*.14f);
    }
}
internal sealed partial class TraumaState
{
    internal void ClinicalStep(float seconds,bool finish)
    {
        if(Terminal || Blood<=0) return;
        StopBleeding();
        Regional&=~Report.Internal;
        Life.SupportAir(seconds);
        Blood=Math.Min(1,Blood+.05f*seconds);
        if(!finish) return;
        Life.Stabilize();
        Heal();
        Pain=0;
        for(int i=0;i<4;i++) limbs[i]=Condition.Healthy;
        Prosthetics=0;
        Life.Missing=0;
        Prone=false;
    }
}

internal sealed partial class FieldSession
{
    float observedUntil=0;
    internal ulong cot=Cases.NoId;
    partial void ReplayBay(ulong id);
    partial void StationTick();
    partial void HandleRescue(ulong sender,Packet p);
    partial void ReceiveRescue(Packet p);
    partial void HearExam(Packet p);
    partial void ClearRescue();
    internal void Deploy()=>SendRescue(RescueAction.Fold);
    internal void SendRescue(RescueAction op,ulong patient=0,int arg=0)
    {
        var p=new Packet{Op=Op.RescueAction,Data=(int)op,Peer=patient,Arg=arg};
        if(op==RescueAction.Restock) {p.CaseId=Cases.Id(Cases.Held(World.Player(Id)));p.Detail.High=++nextTicket;}
        if(wire.Server) Host(Id,p);
        else wire.ToHost(p);
    }
}