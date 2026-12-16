using System;
using System.Collections.Generic;
using System.Reflection;
using LethalTrauma;
using Unity.Netcode;
using UnityEngine;

internal static class PassThree
{
    internal static void Run(Action<bool,string> check)
    {
        Action<Action<bool,string>>[] groups = { Timing, Breathing, Injuries, Movement, MedicineAndFittings, EquipmentAndMonitor, Sessions };
        if (Environment.GetEnvironmentVariable("LT_REVERSE")=="1") Array.Reverse(groups);
        foreach (var group in groups) group(check);
        foreach (float d in new[]{14.99f,15f,15.01f})
            check(Vitals.Nearby(d*d)==(d<=15),"PSY-01 teammate radius "+d);
        foreach (float d in new[]{2.19f,2.2f,2.21f})
            check(Medicine.InRange(d*d)==(d<=2.2f),"AID treatment reach "+d);
    }

    static void Sessions(Action<bool,string> check)
    {
        var old=NetworkManager.Singleton;
        var clients=NetworkManager.clients;
        var time=Time.time;
        NetworkManager.clients=new();
        try
        {
            Time.time=100;
            var server=NetworkManager.Singleton=new NetworkManager(0);
            var host=new FieldSession(new TraumaState(),new Wire(),_=>{},new Cases());
            var remote=NetworkManager.Singleton=new NetworkManager(77);
            var wire=new Wire();
            var state=new TraumaState();
            var peer=new FieldSession(state,wire,_=>{},new Cases());
            Time.time=0;
            peer.Publish(state.State()|Report.Eyes);
            Time.time=.6f;
            check((host.Read(77)&Report.Eyes)!=0,"NET eyes exactly 600 ms");
            Time.time=.601f;
            check((host.Read(77)&Report.Eyes)==0,"NET eyes expired");
            Time.time=3f;
            check((host.Read(77)&Report.Active)!=0,"NET active exactly 3 s");
            Time.time=3.001f;
            check(host.Read(77)==Report.None,"NET expired after 3 s");
            Time.time=100;
            peer.Publish(state.State());
            check((host.Read(77)&Report.Active)!=0,"NET-09 remote status present before disconnect");
            server.Disconnect(77);
            check(host.Read(77)==Report.None && host.Stains(77)==0,"NET-09 disconnect clears immediately");
            host.Close();
            host.Close();
            // The unbound server lets us deliver replies in a controlled order.
            peer.Convert(1);
            Time.time+=4;
            check(!peer.Pending,"NET-06 first request times out");
            peer.Convert(2);
            var receive=typeof(FieldSession).GetMethod("Receive",BindingFlags.NonPublic|BindingFlags.Instance)!;
            void Reply(ulong from,ulong ticket,Op op=Op.Rejected) =>
                receive.Invoke(peer,new object[]{from,new Packet{Actor=77,Op=op,CaseId=Cases.NoId,
                    Peer=77,Data=(int)Care.Epinephrine,Arg=-1,Detail=new Anatomy{High=ticket}}});
            Reply(0,1);
            Reply(44,2);
            check(peer.Pending,"NET-06 stale reply and non-host reply preserve current request");
            Reply(0,2);
            check(!peer.Pending,"NET-06 current ticket retires pending request");
            Reply(0,3,Op.Treated);
            Reply(0,3,Op.Treated);
            check(state.Life.AdrenalineLoad==1,"NET-06 duplicate treatment is applied once");
            peer.Convert(4);
            Reply(0,0);
            check(!peer.Pending,"NET-06 v20 legacy acknowledgement");
            remote.Disconnect(0);
            check(!peer.Connected,"NET-09 server loss unbinds client");
            peer.Close();
            wire.Bind((_,_)=>{});
            check(wire.IsCurrent,"NET-09 rebind after close has one handler");
            NetworkManager.Singleton=new NetworkManager(77);
            check(!wire.IsCurrent,"NET-09 replacement manager invalidates the old wire");
            wire.Close();
        }
        finally
        {
            NetworkManager.clients=clients;
            NetworkManager.Singleton=old;
            Time.time=time;
        }
    }

    static bool Near(float actual,float expected,float epsilon=.0001f) =>
        float.IsFinite(actual) && Math.Abs(actual-expected)<=epsilon;

    static void Tick(Vitals v,float dt,bool press=false,bool held=false,bool run=false,float air=18) =>
        v.Tick(dt,press,false,run,false,air,0,0,held);

    static void Timing(Action<bool,string> check)
    {
        foreach(int fps in new[]{30,60,144})
        {
            float dt=1f/fps;
            var body=new TraumaState();
            body.Hit(Impact.Wound,15,true,20,20,15);
            var life=body.Life;
            int coughs=0;
            life.RespiratoryEvent=e=>{if(BreathEvent.Kind(e)==Breath.Cough) coughs++;};
            for(int i=0;i<10*fps;i++)
            {
                Tick(life,dt,i==0,true,true);
                body.Circulate(dt,false);
            }
            check(coughs==1 && Near(body.Blood,.965f) && Near(life.LungAir,.945f),
                $"SYS-07 10s hold and circulation at {fps} fps");
            var snapshot=(life.GaspStarted,life.Gasp,life.Rhythm,life.LungAir,life.SpO2,life.CO2,life.Fog,body.Blood);
            Tick(life,0,true,true);
            body.Circulate(0,true);
            check(snapshot==(life.GaspStarted,life.Gasp,life.Rhythm,life.LungAir,life.SpO2,life.CO2,life.Fog,body.Blood) &&
                coughs==1 && float.IsFinite(life.Lid) && float.IsFinite(life.HeadTilt),
                $"SYS-07 paused cough at {fps} fps");
            var dose=new Vitals();
            dose.Inject();
            dose.Inject();
            int pants=0,damage=0;
            dose.RespiratoryEvent=e=>{if(BreathEvent.Kind(e)==Breath.Pant) pants++;};
            for(int i=0;i<36*fps;i++)
            {
                Tick(dose,dt,air:1000);
                damage+=dose.TakeStrain();
            }
            check(pants==32 && damage==20 && Near(dose.Crash,34,.01f) && Near(dose.AdrenalineLoad,1.28f),
                $"SYS-07 acute pant cadence at {fps} fps ({pants} events)");
        }
    }

    static void Breathing(Action<bool,string> check)
    {
        // Keep diffusion and expenditure below one float ULP at the exact SpO2 boundary.
        foreach(int percent in new[]{76,75,74})
        {
            var v=new Vitals();
            v.SyncWater(0);
            typeof(Vitals).GetProperty(nameof(Vitals.SpO2),BindingFlags.Instance|BindingFlags.NonPublic)!
                .SetValue(v,percent/100f);
            int gasps=0;
            v.RespiratoryEvent=e=>{if(BreathEvent.Kind(e)==Breath.Gasp) gasps++;};
            Tick(v,.01f,air:1_000_000);
            check(v.SpO2==percent/100f && gasps==(percent<75?1:0),$"AIR-04 breathing reflex at {percent}%");
            v.Oxygen();
            Tick(v,1);
            check(v.SpO2>=.94f && gasps==(percent<75?1:0),$"AIR-04 no residual reflex after oxygen {percent}%");
        }
        foreach(var (step,expected) in new[]{(249,false),(250,true),(251,true),(699,true),(700,true),(701,false)})
        {
            var v=new Vitals{Pressure=.35f};
            void FullBreath()
            {
                v.SyncWater(0);
                Tick(v,1.6f,true,true);
                Tick(v,.01f);
            }
            FullBreath();
            Tick(v,(step-161)/100f);
            FullBreath();
            check(Near(v.Pressure,expected?.21f:.35f),$"PSY-04 interval {step} ticks, pressure {v.Pressure}");
        }
    }

    static void Injuries(Action<bool,string> check)
    {
        // The expected source groups follow the guide, independently of InjuryRules.
        var body=new TraumaState();
        var rng=new System.Random(422);
        Limb? Pick(string name,int damage,int threshold=50,Limb? area=null,
            CauseOfDeath cause=CauseOfDeath.Bludgeoning) =>
            InjuryRules.Pick(body,cause,new DamageContext(name,area),damage,threshold,rng);
        foreach(var (names,delta,region) in new[]{
            ("SandSpiderAI CrawlerAI",-10,"leg"),("BlobAI",10,"leg"),
            ("ButlerEnemyAI BushWolfEnemy PumaAI",-15,"arm"),
            ("BaboonBirdAI HoarderBugAI",10,"arm"),("CadaverBloomAI GiantKiwiAI SpikeRoofTrap",0,"arm"),
            ("NutcrackerEnemyAI RadMechAI VehicleCollisionTrigger",0,"leg"),
            ("ElevatorAnimationEvents VehicleController Landmine Turret",0,"any")})
        foreach(string name in names.Split(' '))
        foreach(int threshold in new[]{10,50,65})
        {
            int boundary=Math.Max(1,threshold+delta);
            var zone=Pick(name,boundary,threshold);
            check(Pick(name,boundary-1,threshold)==null && zone is >=Limb.LeftLeg and <=Limb.RightArm &&
                (region=="any" || (region=="leg")==(zone<=Limb.RightLeg)),
                $"MED-01/03 {name} threshold {threshold}, minimum {boundary}");
        }
        foreach(string source in ("CaveDwellerAI ForestGiantAI Blunt RedLocustBees ButlerBeesEnemyAI "+
            "CentipedeAI PufferAI HauntedMaskItem DressGirlAI SandWormAI SpringManAI StunGrenadeItem "+
            "OutOfBoundsTrigger LassoManAI").Split(' '))
            check(Pick(source,100,cause:CauseOfDeath.Blast)==null,$"MED-01 explicit exclusion {source}");
        foreach(var cause in Enum.GetValues<CauseOfDeath>())
        {
            bool allowed=cause is CauseOfDeath.Snipping or CauseOfDeath.Fan or CauseOfDeath.Blast or
                CauseOfDeath.Crushing or CauseOfDeath.Mauling or CauseOfDeath.Stabbing;
            check(Pick("",49,cause:cause)==null && Pick("",50,cause:cause).HasValue==allowed,
                $"MED-01 unknown source {cause}");
        }
        check(Pick("ClaySurgeonAI",0)==null && Pick("ClaySurgeonAI",1)!=null,"MED-01 minimum positive loss");
        foreach(string source in new[]{"Blade","Shot"})
        {
            check(Pick(source,80)==null && Pick(source,80,area:Limb.Head)==null,$"MED-01 no fallback {source}");
            for(int i=0;i<4;i++)
                check(Pick(source,0,area:(Limb)i)==null && Pick(source,1,area:(Limb)i)==(Limb)i,
                    $"MED-01 targeted event {source} {i}");
        }
        body.Sever(Limb.Head);
        check(Pick("BlobAI",100)==null,"MED-01 terminal body ignores further damage");
        foreach(var reset in new Action<TraumaState>[] {b=>b.ApplyCare(Care.Ship),b=>b.NextDay(),b=>b.Sever(Limb.RightArm)})
        {
            var target=new TraumaState();
            target.Consecutive("BlobAI",15,1);
            reset(target);
            check(target.Consecutive("BlobAI",10,2)==10,"MED-03 reset clears source window");
        }
        Report[] bits={Report.Concussion,Report.Ribs,Report.Lung,Report.Pelvis,Report.Internal};
        for(int mask=0;mask<32;mask++)
        {
            var b=new TraumaState();
            Report set=0;
            for(int i=0;i<bits.Length;i++) if((mask&(1<<i))!=0) set|=bits[i];
            b.Injure(set);
            float cost=1+((set&Report.Ribs)!=0?.16f:0)+((set&Report.Lung)!=0?.38f:0);
            check((b.State()&RegionalInjuries.Mask)==set && b.CanRun==((set&Report.Pelvis)==0) &&
                Near(b.BreathCost,cost) && Near(b.Pain,mask==0?0:.4f),$"MED-06 combination {mask}");
            b.Circulate(44.99f,false);
            var prior=b.Regional;
            b.Circulate(.02f,false);
            check(prior==set && b.Regional==(set&~Report.Concussion) &&
                Near(b.Blood,(set&Report.Internal)==0?1:1-.003f*45.01f),$"MED-06 independent expiry {mask}");
        }
        foreach(bool sprint in new[]{false,true})
        foreach(int hp in new[]{14,15,29,30})
        {
            var b=new TraumaState();
            b.Hit(Impact.Wound,hp,false,15,15,15);
            int level=hp<15?0:hp<30?1:2;
            float drain=(level==0?0:level==1?.0035f:.0085f)*(sprint?1.5f:1);
            check(b.Bleeding==level,$"MED-07 loss {hp} sprint {sprint}");
            b.Circulate(60,sprint);
            check(Near(b.Blood,1-drain*60) && b.Bleeding==(level==2?2:0),$"MED-07 60s loss {hp} sprint {sprint}");
        }
        foreach(var reason in Enum.GetValues<Blackout>())
        {
            if(reason==Blackout.None || reason==Blackout.Cardiac) continue;
            var v=new Vitals {Missing=2};
            v.KnockOut(reason,50,0,0);
            float duration=reason==Blackout.Bleeding?29:24;
            Tick(v,duration-.01f);
            check(v.Down && v.Cause==reason && Near(v.TimeLeft,.01f),$"MED-08 down {reason}");
            Tick(v,.02f);
            check(!v.Down && v.Cause==Blackout.None && v.Recovery==1,$"MED-08 wake {reason}");
        }
    }

    static void Movement(Action<bool,string> check)
    {
        foreach(bool left in new[]{false,true})
        for(int broken=1;broken<=2;broken++)
        {
            var b=new TraumaState();
            for(int i=0;i<broken;i++) b.Hit(Impact.Fall,30,left,20,20,15);
            float[] speeds=broken==1?new[]{.40f,.70f}:new[]{.18f,.35f,.55f};
            for(int i=0;i<=broken;i++)
            {
                if(i>0) b.ApplyCare(Care.Leg);
                check(Near(b.Speed,speeds[i]) && !b.CanRun && !b.CanJump && !b.Crawling,
                    $"MOV-02 left {left} fractures {broken} splints {i}");
            }
            b.ApplyCare(Care.Ship);
            check(b.CanJump && b.CanRun && Near(b.Speed,1),"MOV-02 healed gait");
        }
        foreach(float normal in new[]{.55f,.551f,.707f,.866f,1f})
        foreach(float dot in new[]{0f,.1f,.2f,.7f,1f})
        {
            float up=MotionRules.Downhill(-dot,normal),down=MotionRules.Downhill(dot,normal);
            bool level=normal<=.55f || dot*MathF.Sqrt(1-normal*normal)<=.1f;
            check(level? up==1 && down==1 : up>=.48f && up<1 && down>1 && down<=1.18f,
                $"MOV-04 normal {normal} alignment {dot}");
        }
        foreach(var (world,feet,expected) in new[]{(-20f,3f,3.15f),(-4f,-5f,-4f),(0f,0f,.15f),
            (float.NaN,-2f,-1.85f),(float.PositiveInfinity,9f,9.15f),(2f,1f,2f)})
            check(Near(GlassRules.CameraHeight(world,feet),expected),$"VIS-02 floor clamp {world} {feet}");
        check(GlassRules.ViewFov(66,0)==66 && GlassRules.ViewFov(68,3)==71 &&
            GlassRules.ViewFov(71,5)==71 && GlassRules.ViewFov(float.NaN,0)==66,"VIS-02 normal and sprint FOV");
        foreach(var (w,h) in new[]{(640,480),(2560,1440),(3440,1440),(1280,1024)})
            check(Near(GlassRules.HorizontalProjection(1.54f,w,h)*w/h,1.54f),$"VIS-02 square display pixels {w} {h}");
        float prior=0;
        for(int i=0;i<=100;i++)
        {
            float d=i/100f,alpha=GlassRules.PeripheralAlpha(d,0);
            check(alpha>=prior && alpha<=1 && (i>29 || alpha==0) &&
                alpha==GlassRules.PeripheralAlpha(0,-d),$"VIS-04 radial falloff {i}");
            prior=alpha;
        }
        check(GlassRules.PeripheralAlpha(1,1)==1 && GlassRules.PeripheralAlpha(0,0)==0,
            "VIS-04 transparent centre and opaque corners");
    }

    static void MedicineAndFittings(Action<bool,string> check)
    {
        foreach(bool internalLoss in new[]{false,true})
        foreach(bool heavy in new[]{false,true})
        foreach(var dressing in new[]{Care.Bandage,Care.Pressure})
        {
            var b=new TraumaState();
            if(internalLoss) b.Injure(Report.Internal);
            b.Hit(Impact.Wound,15,false,20,20,15);
            if(heavy) b.Hit(Impact.Wound,15,false,20,20,15);
            b.ApplyCare(dressing,Site.Chest);
            check(b.Bleeding==(heavy && dressing==Care.Bandage?1:0) &&
                (b.Compression!=0)==(dressing==Care.Pressure),$"AID-02 internal {internalLoss} heavy {heavy} {dressing}");
            b.ApplyCare(dressing,Site.Chest);
            b.Circulate(10,false);
            check(b.Bleeding==0 && Near(b.Blood,internalLoss?.97f:1),"AID-02 external care preserves internal loss");
        }
        foreach(var c in Enum.GetValues<Care>())
        {
            if(c==Care.None) continue;
            float seconds=c switch {
                Care.Epinephrine=>1.25f, Care.Bandage=>2, Care.Wake=>2.5f, Care.Pressure=>3,
                Care.Transfusion=>5, Care.Ship=>6, _=>4 };
            foreach(bool self in new[]{false,true})
            {
                var b=new TraumaState();
                if(self) b.Sever(Limb.RightArm);
                if(self && c!=Care.Ship) seconds*=1.5f;
                bool tooSoon=b.Advance(c,seconds-.01f,!self);
                b.Cancel();
                check(!tooSoon && !b.Advance(c,.01f,!self) && b.Advance(c,seconds-.01f,!self)
                    && b.Treatment==Care.None && b.Progress==0,$"AID-04/05 duration and cancel {c} self={self}");
            }
        }
        var pain=new TraumaState();
        pain.Hit(Impact.Wound,50,true,20,20,15);
        pain.ApplyCare(Care.Relief);
        pain.ApplyCare(Care.Pressure);
        pain.Circulate(20,false);
        pain.ApplyCare(Care.Relief);
        pain.Circulate(44.99f,false);
        check(pain.Pain>0 && Near(pain.FeltPain,pain.Pain*.25f),"AID-03 repeated relief just before expiry");
        pain.Circulate(.02f,false);
        check(pain.FeltPain==pain.Pain && pain.ReliefSeconds==0,"AID-03 relief expiry");
        foreach(var kind in new[]{Prosthesis.Basic,Prosthesis.Bionic})
        for(int i=0;i<4;i++)
        foreach(var recovery in new[]{"NextDay","Clinical","Reset"})
        {
            var b=new TraumaState();
            var limb=(Limb)i;
            var site=(Site)(3*i);
            var care=kind==Prosthesis.Basic?Care.Prosthetic:Care.Bionic;
            b.Sever(limb);
            for(int step=0;step<2;step++)
            {
                b.ApplyCare(care,site);
                check(b.Fitted(limb)==Prosthesis.None && b.Bleeding==2-step &&
                    TraumaState.Socket(b.SocketStatus,i)==3,$"PRO-03 blocked {kind} {limb} bandages {step}");
                b.ApplyCare(Care.Bandage,site);
            }
            b.ApplyCare(care,site);
            bool basic=kind==Prosthesis.Basic;
            check(!b.Crawling && b.Fitted(limb)==kind && b.SocketStatus==(int)kind<<(2*i) &&
                Near(b.UseTime,basic && i>=2?1.15f:1) && b.Slots(4)==(basic && i>=2?3:4) &&
                b.CanJump==(!basic || i>=2) && Near(b.Speed,basic && i<2?.75f:1) &&
                Medicine.Readout(Supply.Scanner,b.Monitor,b.State(),default,b.SocketStatus)
                    .Contains(basic?"BASIC":"BIONIC"),$"PRO-04/05 fit {kind} {limb}");
            b.Injure(RegionalInjuries.Mask);
            b.Life.Inject();
            if(recovery=="NextDay") b.NextDay();
            else if(recovery=="Clinical") b.ClinicalStep(5,true);
            else b.Reset();
            check(!b.Injured && b.Bleeding==0 && b.Blood==1 && b.SocketStatus==0 &&
                b.Slots(4)==4 && b.CanJump && b.Life.Missing==0 &&
                (recovery=="Clinical" || b.Life.AdrenalineLoad==0),$"MED-10/PRO-06 {recovery} {kind} {limb}");
        }
    }

    static void EquipmentAndMonitor(Action<bool,string> check)
    {
        var cases=new Cases("Emergency unit;id714");
        foreach(string name in new[]{"Medkit","Medic Bag","First-aid kit","First aid box","Medical kit",
            "Medical bag","Med pack","Health kit","Health pack","Med bag","FirstAidKitItem",
            "MedkitItem","Аптечка","Медицинская аптечка","Аптечка первой помощи","Emergency unit"})
            check(cases.Native(new GrabbableObject {itemProperties=new Item{itemName=name+"(Clone)"}}),
                $"BAG-01 alias {name}");
        check(cases.Native(new GrabbableObject{itemProperties=new Item{itemId=714}}) &&
            !cases.Native(new BeltBagItem{itemProperties=new Item{itemName="Medkit"}}),"BAG-01 custom ID and belt bag exclusion");
        int[] prices={60,8,14,20,12,30,16,35,120,50,75,45,40,110};
        foreach(var supply in Enum.GetValues<Supply>())
        {
            check(prices[(int)supply]==MedicalKit.Price(supply),$"SHOP-01 list price {supply}");
            if(supply==Supply.Empty) continue;
            var bag=new MedicalKit(7);
            for(int i=0;i<4;i++) bag.Replace(i,Supply.Empty,supply);
            int code=StockCode.Encode(bag,Supply.Empty);
            var copy=new MedicalKit(8);
            copy.Load(code-4096);
            check(StockCode.Valid(code) && StockCode.Valid(StockCode.Encode(null,supply)) &&
                !copy.Replace(4,Supply.Empty,supply) && !copy.Replace(-1,Supply.Empty,supply) &&
                copy.Count(supply)==4,$"BAG-02/SAVE-02 full bag and invalid indices {supply}");
        }
        foreach(int stock in new[]{-1,0,1,5,6,7})
        {
            var signal=new BedsideSignal();
            signal.Update(1,new TraumaState().Monitor,stock,0);
            check(signal.Charges==Math.Clamp(stock,0,6),$"BAY-01 displayed charges {stock}");
        }
        foreach(bool reserve in new[]{false,true})
        foreach(int loss in new[]{0,15,75})
        for(int doses=0;doses<=3;doses++)
        {
            var b=new TraumaState();
            if(reserve) b.ApplyCare(Care.Tank);
            b.Hit(Impact.Wound,loss,true,20,20,15);
            for(int i=0;i<doses;i++) b.Life.Inject();
            int raw=b.Monitor;
            int pain=doses>0?0:loss*100/75;
            var screen=new BedsideSignal();
            screen.Update(9,raw,1,0);
            check(TraumaState.DoseStage(raw)==doses && (raw<0)==(doses>=2) &&
                ((raw&TraumaState.ReserveBit)!=0)==reserve && (raw>>15&127)==pain &&
                screen.Oxygen==100 && screen.Bpm==(int)Math.Round(b.Life.Pulse) &&
                Medicine.Readout(Supply.Scanner,raw,b.State(),default).Contains($"PAIN {pain}%"),
                $"ECG-01/03 doses {doses} reserve {reserve} pain {pain}");
        }
    }
}
