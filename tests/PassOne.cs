using System;
using System.Collections.Generic;
using LethalTrauma;
using Unity.Netcode;
using UnityEngine;

internal static class PassOne
{
    internal static void Run(Action<bool,string> check)
    {
        foreach(var (load,expected) in new[]{(1.099f,1),(1.100f,1),(1.101f,2),(2.099f,2),(2.100f,2),(2.101f,3)})
            check(Vitals.StageFor(load)==expected,$"EPI-04 load {load}");
        foreach(var (seconds,expected) in new[]{(89.9f,2),(90f,1),(90.1f,1)})
        {
            var life=new TraumaState().Life;
            life.Inject();
            life.Tick(seconds,false,false,false,false,1000,0,0);
            life.Inject();
            check(life.Toxicity==expected,$"EPI-04 reinject {seconds}");
        }
        foreach(var percent in new[]{76,75,74})
            check((Acoustics.Status(StressStage.Calm,1,percent/100f)&128)==(percent<75?128:0),
                $"AIR-04 voice SpO2 {percent}");
        var v=new TraumaState().Life;
        v.Inject();
        var before=(v.SpO2,v.LungAir,v.Pulse,v.Surge,v.AdrenalineLoad);
        v.Tick(0,false,false,false,false,1000,0,0);
        check(before==(v.SpO2,v.LungAir,v.Pulse,v.Surge,v.AdrenalineLoad),"SYS-07 zero delta vitals");
        // A dose just above a threshold may decay below it before its timer ends.
        foreach(int initial in new[]{1,2})
        {
            var life=new TraumaState().Life;
            for(int i=0;i<initial;i++) life.Inject();
            life.Tick(initial==1?89.9f:44.95f,false,false,false,false,1000,0,0);
            if(initial==2) check(life.TakeStrain()==20,"EPI-04 consume prior acute crash");
            life.Inject();
            life.Tick(initial==1?35:5,false,false,false,false,1000,0,0);
            check(initial==1?life.Crash==35 && life.TakeStrain()==20:life.Arrest && life.TakeStrain()==40,
                $"EPI-04 decay preserves stage {initial+1} consequence");
        }
        var kit=new MedicalKit(0);
        var read=new MedicalKit(ulong.MaxValue-1);
        int radix=(int)Supply.Bionic+1;
        bool slots=true;
        for(int code=0;code<radix*radix*radix*radix;code++)
        {
            int digits=code;
            for(int i=0;i<4;i++,digits/=radix)
                slots&=kit.Replace(i,kit[i],(Supply)(digits%radix));
            int packed=kit.Pack();
            read.Load(packed);
            slots&=MedicalKit.ValidPack(packed);
            for(int i=0;i<4;i++) slots&=kit[i]==read[i];
        }
        check(slots,"NET-03 four slots both encodings");
        for(int mask=0;mask<16;mask++)
        {
            var body=new TraumaState();
            bool valid=true;
            for(int i=0;i<4;i++)
            {
                Limb limb=(Limb)i;
                Care splint=Care.LeftLeg+i;
                var hit=i<2?Impact.Fall:Impact.Blow;
                body.Hit(hit,30,i%2==0,20,20,0);
                valid&=body[limb]==Condition.Broken;
                body.ApplyCare(splint);
                valid&=body[limb]==Condition.Splinted;
                if((mask&(1<<i))==0) continue;
                valid&=body.Sever(limb) && !body.Sever(limb);
                body.Hit(hit,30,i%2==0,20,20,0);
                body.ApplyCare(splint);
                valid&=body[limb]==Condition.Missing &&
                    (body.State()&(TraumaState.SupportBit(limb)|TraumaState.Need(splint)))==0;
            }
            check(valid,$"MED-05 fracture splint loss mask {mask}");
        }
        var series=new TraumaState();
        series.Consecutive("BlobAI",10,0);
        check(series.Consecutive("BlobAI",10,5.999f)==20 &&
              series.Consecutive("BlobAI",10,6)==30 &&
              series.Consecutive("BlobAI",10,6.001f)==10,"MED-03 initial six-second window");
        RoundTrip(check);
    }

    static void RoundTrip(Action<bool,string> check)
    {
        var old=NetworkManager.Singleton;
        var clients=NetworkManager.clients;
        NetworkManager.clients=new Dictionary<ulong,NetworkManager>();
        try
        {
            var anatomy=new Anatomy();
            for(int i=0;i<(int)Site.None;i++) anatomy[(Site)i]=(Lesion)(1+i%5);
            NetworkManager.Singleton=new NetworkManager(0);
            var host=new Wire();
            NetworkManager.Singleton=new NetworkManager(1);
            var peer=new Wire();
            Packet got=default;
            int deliveries=0;
            ulong from=0;
            void Receive(ulong sender,Packet p){got=p;from=sender;deliveries++;}
            host.Bind(Receive);
            peer.Bind(Receive);
            foreach(var wire in new[]{host,peer})
            {
                bool exact=true;
                var manager=NetworkManager.clients[wire.Id].CustomMessagingManager;
                void Send(Packet p,int length)
                {
                    int prior=deliveries;
                    if(wire.Server) wire.To(1,p); else wire.ToHost(p);
                    exact&=deliveries==prior+1 && from==wire.Id && got.Op==p.Op &&
                        manager.LastLength==length && got.Actor==p.Actor && got.Peer==p.Peer &&
                        got.CaseId==p.CaseId && got.Data==p.Data && got.Arg==p.Arg && got.Stock==p.Stock &&
                        got.Point.Equals(p.Point) && got.Stress==p.Stress &&
                        got.Detail.Low==p.Detail.Low && got.Detail.High==p.Detail.High;
                }
                foreach(Op op in Enum.GetValues<Op>())
                {
                    if(op==Op.Stain || op==Op.Inhale) continue;
                    Send(new Packet{Op=op,Actor=ulong.MaxValue,Peer=0,CaseId=ulong.MaxValue,
                        Data=int.MinValue,Arg=int.MaxValue,Stock=-1,Point=new Vector3{x=1,y=-2,z=.25f},Detail=anatomy},
                        op==Op.Status?69:68);
                }
                Send(new Packet{Op=Op.Inhale,Actor=ulong.MaxValue,Data=BreathEvent.Pack(Breath.Exhale,1,.6f)},11);
                Send(new Packet{Op=Op.Stain,Actor=0,Peer=0xABCDEF123456UL},15);
                bool flags=true;
                foreach(StressStage stage in Enum.GetValues<StressStage>())
                for(int mask=0;mask<8;mask++)
                {
                    byte value=(byte)((int)stage|(mask<<5));
                    Send(new Packet{Op=Op.Status,Stress=value,Detail=anatomy,Peer=ulong.MaxValue},69);
                    flags&=Acoustics.Stage(got.Stress)==stage && (got.Stress>>5)==mask;
                    for(int i=0;i<(int)Site.None;i++)
                        flags&=got.Detail[(Site)i]==(Lesion)(1+i%5);
                }
                check(flags,$"NET-03 stress flags and anatomy from {wire.Id}");
                bool monitor=true;
                for(int dose=0;dose<4;dose++)
                {
                    var model=new TraumaState();
                    for(int j=0;j<dose;j++) model.Life.Inject();
                    Send(new Packet{Op=Op.Status,Arg=model.Monitor},69);
                    monitor&=TraumaState.DoseStage(got.Arg)==dose && (got.Arg<0)==(dose>=2) &&
                        (got.Arg&255)==(int)Math.Round(model.Life.Pulse) &&
                        ((got.Arg>>8)&127)==100 && ((got.Arg>>22)&127)==100;
                }
                check(monitor,$"ECG-01 signed status from {wire.Id}");
                check(exact,$"NET-02 v20 all ops and lengths from {wire.Id}");
            }
            host.Close();peer.Close();
        }
        finally {NetworkManager.clients=clients;NetworkManager.Singleton=old;}
    }
}