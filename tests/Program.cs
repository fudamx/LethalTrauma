using System;
using System.Reflection;
using GameNetcodeStuff;
using LethalTrauma;
using UnityEngine;
using Unity.Netcode;
using UnityEngine.InputSystem;

int count = 0;
{
    int Cycles(bool running)
    {
        int breaths=0;
        var life=new Vitals { AutoBreathing=true, Pulse=running?145:72 };
        life.RespiratoryEvent=data=>{if(BreathEvent.Kind(data)==Breath.Inhale) breaths++;};
        for(int i=0;i<1200;i++) life.Tick(.05f,false,false,running,false,18,0,0);
        Check(!life.Down && life.SpO2>.8f && life.LungAir>.3f,"automatic breathing sustains air");
        return breaths;
    }
    int rest=Cycles(false);
    Check(rest>0 && Cycles(true)>rest,"automatic cadence follows exertion");
    var v=new Vitals{AutoBreathing=true};
    v.SyncWater(.35f);
    v.Tick(.8f,false,false,false,true,18,0,0);
    Check(!v.Inhaling && v.LungAir<.4f,"never auto inhale underwater");
    v.Tick(2,true,false,false,false,18,0,0,true);
    Check(v.Holding,"manual hold overrides automatic breathing");
    v.Tick(.1f,false,false,false,false,18,0,0);
    Check(!v.Holding,"manual release");
    var dollState=new TraumaState();
    Check(dollState.Segment(0)==0 && dollState.HudStatus("")=="","healthy mannequin");
    dollState.Details.Record(Site.RightHand,Lesion.Bruise);
    Check(dollState.Segment(11)==1 && dollState.Segment(8)==0,"localized bruise");
    dollState.Details.Record(Site.LeftForearm,Lesion.Fracture);
    Check(dollState.Segment(7)==2,"fracture marked");
    dollState.Dressings=1<<(int)Site.LeftForearm;
    Check(dollState.Segment(7)==4,"dressing outline");
    dollState.Sever(Limb.LeftLeg);
    var isolated=new TraumaState();
    isolated.Sever(Limb.LeftLeg);
    Check(isolated.Pain>.1f && isolated.Segment(13)==0,"severing leg does not bruise chest");
    Check(dollState.Segment(0)==6 && dollState.Segment(1)==5 && dollState.Segment(2)==5 && dollState.Segment(3)==0,"severed leg and stump");
}

void Check(bool condition, string description)
{
    if (!condition) throw new Exception("FAIL: " + description);
    count++;
    Console.WriteLine("OK  " + description);
}
{
    Check(AuditRules.Unique(1) && !AuditRules.Unique(0) && !AuditRules.Unique(2),"LT-01 ambiguous cargo anchors");
    Check(AuditRules.NeedWarm(4) && !AuditRules.NeedWarm(5) && !AuditRules.NeedWarm(8),"LT-02 warm capacity");
    var prop=new GrabbableObject{NetworkObjectId=81,IsSpawned=true};
    Check(AuditRules.Live(prop,81) && !AuditRules.Live(prop,82),"LT-04 exact object");
    prop.IsSpawned=false;
    Check(!AuditRules.Live(prop,81),"LT-03 despawn");
    Check(AuditRules.Optional(typeof(MovementHook)) && !AuditRules.Optional(typeof(DamageHook)),"LT-05 optional patches");
    Check(Math.Abs(1f/GlassRules.HorizontalProjection(1,2560,1440)-16f/9)<.00001f,"LT-06 widescreen");
    Check(!AuditRules.Stock(-1.04f,-1.001f),"LT-07 external depth");
    Check(!AuditRules.Visible(false,1) && !AuditRules.Visible(true,0) && AuditRules.Visible(true,1),"LT-08 canvas visibility");
    var gate=new HostGate();
    for(ulong i=1;i<=70;i++) {gate.Begin(i,out _);gate.Remember(i,new Packet{Arg=(int)i});}
    Check(!gate.Begin(70,out var priorDecision) && priorDecision.Arg==70 && !gate.Begin(1,out _),"LT-S03 bounded replay");
    for(int i=0;i<32;i++) gate.Admit(1,true);
    Check(!gate.Admit(1,true) && gate.Admit(2,true),"LT-S02 telemetry quota");
    var rng428=new System.Random(428);
    foreach(int size in new[]{11,50,189,778,937,8000})
    {
        var data=new System.Collections.Generic.List<float>();
        for(int i=0;i<size;i++) data.Add(rng428.Next(-20,21));
        var sorted=data.ToArray();Array.Sort(sorted);
        Check(MotionRules.SupportHeight(data)==sorted[size/50],"torso support quantile "+size);
    }
    foreach(var (preset,trail,spray) in new[]{(BloodPreset.Full,1000,800),(BloodPreset.Balanced,500,200),(BloodPreset.Light,150,50)})
    {
        int visibleTrails=0,visibleImpacts=0;
        for(int i=0;i<1800;i++)
            if(TraceRules.VisibleMark(i,1000,800,preset))
            {
                if(i<1000) visibleTrails++;
                else visibleImpacts++;
            }
        Check(visibleTrails==trail && visibleImpacts==spray,"independent blood budgets "+preset);
        Check(TraceRules.VisibleMark(999,1000,800,preset) && TraceRules.VisibleMark(1799,1000,800,preset),"retain most recent blood "+preset);
    }
    Check(Sections.Threshold(15,1)==15 && Sections.Threshold(0,2)==0,"difficulty preserves defaults and disabled wounds");
    Check(Sections.Threshold(50,2)==25 && Sections.Threshold(25,.5f)==50,"difficulty scales thresholds");
    Check(Sections.Group("Comfort","BloodPreset")==Sections.Hud && Sections.Group("Comfort","HeartbeatVolume")==Sections.Audio,"split comfort group");
    Check(Sections.Group("Controls","Carry")==Sections.Controls && Sections.Group("Trauma","BlackoutSeconds")==Sections.Core,"migrate gameplay and keys");
    var batch=new BloodBatch {count=BloodBatch.Capacity};
    for(int i=0;i<batch.count;i++)
        batch.input[i]=new BloodBatch.Input {age=i%294,size=1,kind=Print.Pool,style=i%4,x=i,y=0,z=0};
    batch.Run();
    Check(batch.output[1799].distant && !batch.output[0].distant,"blood visibility margin");
    Check(batch.output[290].fade==TraceRules.Fade(290) && batch.output[0].height==.192f,"worker drying");
    var parallel=(BloodBatch.Output[])batch.output.Clone();
    batch.RunSerial();
    Check(System.Linq.Enumerable.SequenceEqual(parallel,batch.output),"serial parity for both blood pools");
    foreach(int n in new[]{0,1,127,128,129,255,256,257,1000,1799,1800})
    {
        batch.count=n;
        System.Array.Clear(batch.output,0,batch.output.Length);
        batch.Run();
        Check(System.Linq.Enumerable.SequenceEqual(System.Linq.Enumerable.Take(batch.output,n),
              System.Linq.Enumerable.Take(parallel,n)) &&
              (n==batch.output.Length || batch.output[n].width==0),"blood worker bounds "+n);
    }
    Check(TraceRules.VisibleMark(0,1000,800,default),"full trail by default");
    Check(TraceRules.Step==.35f && TraceRules.DropDelay==.5f,"drop cadence");
    var victim=new TraumaState();
    Check(!victim.Wrap(20),"healthy player avoids cocoon");
    Check(victim.Wrap(30,true) && victim.Web==25 && victim.Immobile,"injured spider cocoon immobilizes");
    victim.AdvanceThreats(8);
    Check(victim.Wrap(20,true) && victim.Web==17,"repeated collision cannot extend web");
    victim.FreeWeb();
    Check(!victim.Immobile && victim.Wrap(20,true) && victim.Web==0,"rescue grants escape time");
    victim.AdvanceThreats(5);
    victim.Sever(Limb.LeftLeg);
    Check(victim.Wrap(1) && victim.Web==15,"amputee minimum web duration");
    victim.AdvanceThreats(15);
    Check(!victim.Immobile && victim.WebGrace>0,"natural web expiry");
    Check(TraumaState.Vulnerable(victim.State(),100) && TraumaState.Vulnerable(Report.Down,90) &&
        TraumaState.Vulnerable(Report.None,15) && !TraumaState.Vulnerable(Report.Prone,100),"prey priority");
    victim.Survived=Predator.Barber;
    Check(!victim.CanSurvive(Predator.Barber) && victim.CanSurvive(Predator.Dog),"first maul per species");
    victim.Escape=10;
    victim.StrikeGrace=5;
    victim.AdvanceThreats(6);
    Check(victim.StrikeGrace==0 && victim.Escape==4,"silence extends only the escape window");
    victim.AdvanceThreats(5);
    Check(victim.Escape==0,"holding breath cannot block future attacks indefinitely");
    victim.Reset();
    Check(victim.CanSurvive(Predator.Barber) && victim.WebGrace==0,"new life resets hazards");
    Check(Acoustics.Audible(BreathEvent.Pack(Breath.Panic,1,1),false),"panic exhale alerts dogs");
    victim.Life.Apparition();
    Check(victim.Life.Glitch==1 && victim.Life.Haunt>0,"haunt starts");
    victim.AdvanceThreats(8);
    Check(victim.Life.Glitch==0 && victim.Life.Haunt==0,"haunt fades");
    victim.Life.Obstructed=true;
    for(int i=0;i<100 && !victim.Life.Down;i++) victim.Life.Tick(.1f,true,false,false,false,20,0,0,true);
    Check(victim.Life.Down && victim.Life.SpO2<.45f && victim.Life.LungAir<.1f,"flea blocks manual intake to blackout");
    Check(Acoustics.Stage(0xe4)==StressStage.Panic,"web and visor bits leave stage intact");
}
for(int bits=0;bits<16;bits++)
{
    var model278=new TraumaState();
    for(int k=0;k<4;k++)
        if((bits&(1<<k))!=0) Check(model278.Sever((Limb)k),"sever limb "+k+" in "+bits);
    var flags278=model278.State();
    bool crawl278=(bits&3)!=0;
    Check(model278.Crawling==crawl278 && TraceRules.Crawl(flags278)==crawl278,"local and remote crawl "+bits);
    Check(TraceRules.HasHand(flags278,true)==((bits&4)==0) &&
          TraceRules.HasHand(flags278,false)==((bits&8)==0),"independent pull arms "+bits);
    Check(model278.Speed>0 && (bits!=15 || model278.Speed<.04f),"mobility including spinal crawl "+bits);
}
{
    var expected=new[]{CrawlStyle.Prone,CrawlStyle.Tripod,CrawlStyle.Tripod,CrawlStyle.Paired,
        CrawlStyle.Prone,CrawlStyle.SameSide,CrawlStyle.Diagonal,CrawlStyle.Single,
        CrawlStyle.Prone,CrawlStyle.Diagonal,CrawlStyle.SameSide,CrawlStyle.Single,
        CrawlStyle.Prone,CrawlStyle.LegPush,CrawlStyle.LegPush,CrawlStyle.Spine};
    for(int bits=0;bits<16;bits++)
    {
        var loss=(Report)(bits<<8);
        var gait=new CrawlPattern(loss);
        Check(gait.Style==expected[bits],"crawl support pattern "+bits);
        if((bits&3)==0) continue;
        Check(gait.Arm==((bits&4)>>2)-((bits&8)>>3) && gait.Leg==(bits&1)-((bits&2)>>1),
            "mirror limb signs "+bits);
        var clock=new CrawlMotor();
        float hi=0,lo=10;
        for(int frame=1;frame<=240;frame++)
        {
            clock.Step(loss,frame,1/120f,true);
            float once=clock.Phase;
            clock.Step(loss,frame,1/120f,true);
            if(clock.Phase!=once) throw new Exception("multiple speed reads advanced phase");
            if(frame<65) continue;
            hi=Math.Max(hi,clock.Drive);
            lo=Math.Min(lo,clock.Drive);
        }
        Check(hi>2 && lo<hi*.18f,"power stroke and recovery "+bits);
        float Travel(int fps)
        {
            var motor=new CrawlMotor();
            float distance=0;
            for(int frame=0;frame<fps*5;frame++)
            {
                motor.Step(loss,frame,1f/fps,true);
                distance+=motor.Drive/fps;
            }
            return distance;
        }
        Check(Math.Abs(Travel(30)-Travel(120))<.12f,"consistent crawl distance at 30 and 120 fps "+bits);
        clock.Step(loss,241,.02f,false);
        Check(clock.Drive==0,"no idle creep "+bits);
        float x=0,y=1;
        gait.Steer(ref x,ref y,hi);
        Check(Math.Sign(x)==Math.Sign(gait.Bias) && Math.Abs(x*x+y*y-1)<.0001f,"steer without acceleration "+bits);
        if(gait.Style==CrawlStyle.Tripod || gait.Style==CrawlStyle.Paired)
            Check((gait.HandPhase(0,true)==gait.HandPhase(0,false))==(gait.Style==CrawlStyle.Paired),
                "alternate on one leg and synchronise with no legs");
    }
}
foreach(string bone280 in new[]{"head","spine.004","mixamorig:head","tank","helmet.rim","backpack",
    "scavmodel_backpack","oxygen_tank.l","airpack","visor_glass","helmet","visorrim"})
    Check(MotionRules.EquipmentBone(bone280) || MotionRules.Gear(bone280),"exclude first person obstruction "+bone280);
foreach(string bone280 in new[]{"spine.002","spine.003","chest","shoulder.l","arm.r_upper","hips",
    "arm.l_lower","arm.r_lower","hand.l","hand.r","mixamorig:leftforearm","scavmodel"})
    Check(!MotionRules.EquipmentBone(bone280) && !MotionRules.Gear(bone280),"connected first-person body "+bone280);
{
    Check(GlassRules.Opening(0,0)==1 && GlassRules.Opening(.8f,.65f)==0 && GlassRules.Opening(0,.89f)==0,"helmet rim mask");
        var suitBlood=new ContactBlood();
        suitBlood.Injury(10,0);
        float firstMark=suitBlood.Torso;
        suitBlood.Injury(0,Report.LostRightArm);
        Check(firstMark>0 && suitBlood.Torso>firstMark && suitBlood.Right>0 && suitBlood.Left==0,"damage and limb loss accumulate");
        Check(TraceRules.SmearWidth(0)==1 && TraceRules.SmearWidth(90)<1 && TraceRules.SmearWidth(240)>.3f,"drying narrows smears");
        Check(MotionRules.Downhill(1,1)==1 && MotionRules.Downhill(-1,.7f)<MotionRules.Downhill(-1,.95f) && MotionRules.Downhill(-1,.95f)<1 &&
        MotionRules.Downhill(.1f,.7f)==1 && MotionRules.Downhill(1,.4f)==1,"uphill slows, flat and transverse stay neutral");
    Check(MotionRules.Downhill(1,.7f)>MotionRules.Downhill(1,.95f) &&
        MotionRules.Downhill(1,.95f)>MotionRules.Downhill(.5f,.95f) &&
        MotionRules.Downhill(.5f,.95f)>1,"downhill assist scales with grade and alignment");
    Check(!MotionRules.EquipmentBone("neck") && !MotionRules.EquipmentBone("collar"),"preserve ordinary neck and collar weights");
    var faces288=MotionRules.SuitFaces(new[]{0,1,2,1,2,3,2,3,4,0,4,1},new[]{1f,.0001f,0,0,0});
    Check(faces288.AsSpan().SequenceEqual(new[]{2,3,4}),"any arm influence excludes the entire triangle");
    Check(GlassRules.Dome(0,0)==1 && GlassRules.Dome(1,1)<GlassRules.Dome(1,0),"dome bends edges without changing centre");
    Check(Math.Abs(GlassRules.Arc(.2f,.4f,true)-GlassRules.Arc(.8f,.4f,false))<.000001f,"wipe arcs mirror by hand");
    Check(GlassRules.Coverage(.1f,.5f)==0 && GlassRules.Coverage(.9f,.5f)==1,"wipe only clears swept area");
    Check(GlassRules.Coverage(0,0)==1 && GlassRules.Coverage(1,1)==0,"complete wipe range");
    Check(GlassRules.Streak(.2f,.3f,0,2)>GlassRules.Streak(.2f,.3f,0,1) && GlassRules.Streak(.2f,.3f,0,0)==0,"wipe streak dries");
    Check(MotionRules.FirstPerson(true,false,true,false),"local body active");
    Check(!MotionRules.FirstPerson(false,false,true,false),"remote suit remains untouched");
    Check(!MotionRules.FirstPerson(true,true,true,false),"F3 restores head and equipment");
    Check(!MotionRules.FirstPerson(true,false,false,false),"no body override on death");
    Check(!MotionRules.FirstPerson(true,false,true,true),"no body override during collapse or transport");
    foreach(float radius in new[]{.08f,.12f,.4f})
        Check(MotionRules.CameraRadius(radius)==Math.Min(radius,.12f),"camera limited by capsule "+radius);
    foreach(string arm in new[]{"shoulder.L","arm.L_upper","arm.R_lower","upper_arm.L","forearm","hand","finger4.L.001","mixamorig:RightHand"})
        Check(MotionRules.ArmBone(arm),"remove arm chain "+arm);
    foreach(string torso in new[]{"spine.003","thigh.L","foot.R","hips"})
        Check(!MotionRules.ArmBone(torso),"preserve suit "+torso);
    float previousFloor=0;
    for(int i=0;i<60;i++)
    {
        float h=MotionRules.FloorHeight(i*.005f,0);
        Check(h>=.15f && h>=previousFloor && (i==0 || h-previousFloor<.00501f),"continuous floor "+i);
        previousFloor=h;
    }
    Check(!MotionRules.EquipmentBone("spine.003") && !MotionRules.Gear("upper_collar"),"preserve upper chest and collar geometry");
    Check(MotionRules.CrawlPitch(90)==78 && MotionRules.CrawlPitch(-90)==-85 &&
        MotionRules.CrawlPitch(45)==45 && MotionRules.CrawlPitch(0)==0,"limit vertical pitch without altering ordinary view");
}
Check(BoneNames.InvalidMask(3558,3558,false,Report.LostLegs|Report.LostLeftArm),"reject complete LOD2 loss");
Check(BoneNames.InvalidMask(2302,2302,false,Report.LostLeftArm),"reject complete LOD3 loss");
Check(!BoneNames.InvalidMask(7998,4717,false,Report.Loss),"retain valid torso");
Check(BoneNames.InvalidMask(2863,2863,true,Report.LostLeftArm),"one arm cannot hide both sleeves");
Check(!BoneNames.InvalidMask(2863,2863,true,Report.LostArms),"both sleeves can disappear");
{
    Check(PanelLayout.PatientVitals(new TraumaState().Monitor)=="Blood 100%   SpO2 100%   72 BPM","inspection decodes patient telemetry");
    Check(PanelLayout.PatientVitals(0)=="Scanning...","no fabricated pulse without data");
    Check(PanelLayout.Priority(Report.Blood|Report.Leg,true,"U")=="[LMB] Bandage","bleeding takes priority over splint");
    Check(PanelLayout.Priority(Report.Down,true,"K")=="[K] Revive","custom wake binding");
    Check(PanelLayout.Priority(Report.Leg|TraumaState.FractureBit(Limb.RightLeg),true,"U")=="[LMB] Splint right leg","inspection matches automatic splint side");
    var window=new FrameWindow();
    Check(!window.Add(float.NaN) && !window.Add(0),"ignore invalid frame samples");
    for(int i=0;i<95;i++) window.Add(.02f);
    for(int i=0;i<4;i++) window.Add(.021f);
    Check(window.Add(.021f) && window.Summary.Contains("100 frames") && window.Summary.Contains("p95 20"),"p95 excludes slowest five percent");
    window.Add(.5f); window.Reset();
    Check(window.Summary=="" && !window.Add(1.6f),"diagnostic sessions do not share timings");
    var vitals=new Vitals();
    Check(vitals.PulseText=="Pulse 72 BPM","resting pulse is visible");
    var key=vitals.HudKey("Q","V","");
    vitals.Pulse=72.3f;
    vitals.SyncWater(.96f);
    Check(vitals.HudKey("Q","V","")==key,"fractional pulse and air within a segment keep the HUD stable");
    Check(vitals.HudKey("Q","V","Bleeding")!=key,"status changes invalidate the HUD");
    Check(vitals.HudKey("B","V","")!=key && vitals.HudKey("Q","C","")!=key,"key rebinding invalidates the HUD");
    vitals.SyncWater(.875f);
    Check(vitals.HudKey("Q","V","").air==7 && vitals.AirGauge=="[|||||||.]","air segment key matches the displayed bar");
    vitals.Pulse=155.6f;
    Check(vitals.HudKey("Q","V","").pulse==156,"HUD pulse key uses the displayed rounding");
    Check(vitals.PulseText=="Pulse 156 BPM","pulse rounds during exertion");
    Vector3 V(float x,float y,float z=0)=>new Vector3{x=x,y=y,z=z};
    var points=new[]{V(0,0),V(1,0),V(1,1),V(0,1),V(0,0),V(1,1),
        V(3,0),V(4,0),V(3,1),V(5,5),V(6,6)};
    var edges=new SuitEdges(points,new[]{new[]{0,1,2,4,5,3},new[]{6,7,8}});
    Check(edges.Count==2 && edges.Loops[0].Rim.Length==4 && edges.Loops[1].Rim.Length==3,"UV seams weld, separate openings");
    var pair=new SuitEdges(points,new[]{new[]{0,1,2,4,5,3},new[]{6,7,8}});
    var rightRim=pair.TakeNearest(points,V(3.3f,.3f),.5f);
    Check(rightRim!=null && rightRim.Rim.Length==3 && pair.Count==1 &&
        pair.TakeNearest(points,V(3.3f,.3f),.5f)==null,"right stump consumes only its own contour");
    var leftRim=pair.TakeNearest(points,V(.5f,.5f),.5f);
    Check(leftRim!=null && leftRim.Rim.Length==4 && leftRim!=rightRim && pair.Count==0,
        "left stump remains available following right leg loss");
    var cut279=new bool[points.Length];
    cut279[4]=true;
    var selective=new SuitEdges(points,new[]{new[]{0,1,2,4,5,3},new[]{6,7,8}},cut279);
    Check(selective.Count==1 && selective.Loops[0].Rim.Length==4,"ignore unrelated collar opening across welded UV seam");
    var surface=new CapGeometry();
    var verts=new System.Collections.Generic.List<Vector3>(points);
    var uv=new System.Collections.Generic.List<Vector2>(new Vector2[points.Length]);
    surface.Append(verts,uv,edges);
    int size=1+CapGeometry.Segments*CapGeometry.Rings;
    Check(CapGeometry.Segments>=32 && CapGeometry.Rings==4 && verts.Count==points.Length+size*2+2*CapGeometry.Segments+2,"dense cap topology");
    int first=points.Length,second=first+size+CapGeometry.Segments;
    Check(verts[first].x==.5f && verts[first].y==.5f && verts[second].x>3,"independent cap centres");
    Check(uv[first].x==.5f && uv[first].y==.5f && uv.TrueForAll(t=>t.x>=0 && t.x<=1 && t.y>=0 && t.y<=1),"single UV disk");
    Check(verts[first].z>verts[first+65].z,"core recessed relative to muscle");
    bool valid=true;
    for(int k=0;k<surface.Triangles.Count;k+=3)
    {
        int a=surface.Triangles[k],b=surface.Triangles[k+1],c=surface.Triangles[k+2];
        valid &= a>=first && b>=first && c>=first && (a<second)==(b<second) && (b<second)==(c<second);
        valid &= (uv[b].x-uv[a].x)*(uv[c].y-uv[a].y)-(uv[c].x-uv[a].x)*(uv[b].y-uv[a].y)>0;
    }
    Check(valid && surface.Triangles.Count==3*((2*CapGeometry.Rings+1)*CapGeometry.Segments*2+2),"no UV folds or bridges");
    var originalCore=verts[second];
    points[1].z=.4f;
    verts.Clear();verts.AddRange(points);
    uv.Clear();uv.AddRange(new Vector2[points.Length]);
    surface.Append(verts,uv,edges);
    Check(verts[first].z>.1f && verts[second].Equals(originalCore),"animated boundary follows only its limb");
    var solid=new SuitEdges(points,new[]{new[]{0,1,2,0,2,6,0,6,1,1,6,2}});
    Check(solid.Count==0,"no extra faces inside a closed mesh");
}
Check(BoneNames.Sleeve("shoulder.L")==Report.LostLeftArm && BoneNames.Sleeve("arm.R_upper")==Report.LostRightArm,"v81 sleeve roots");
Check(BoneNames.Sleeve("spine.003")==0,"never collapse shared sleeve root");
Check(BoneNames.CanMaskSleeve(Report.LostLeftArm,14,14) && BoneNames.CanMaskSleeve(Report.LostRightArm,14,14),"retain animated side");
Check(!BoneNames.CanMaskSleeve(Report.LostLeftArm,29,0) && !BoneNames.CanMaskSleeve(Report.LostArms,14,14),"reject invalid sleeve mapping");
{
    int phase276=0,accepted276=0;
    for(int i=1;i<=3000;i++)
        if(TraceRules.AdmitHit(ref phase276)) accepted276++;
    Check(accepted276==1000 && phase276==0,"one splash per three environment hits");
    Check(TraceRules.Alignment(0)==0 && TraceRules.Alignment(.5f)==0 && TraceRules.Alignment(.8f)==1,"reject vertical rail faces");
    Check(Math.Abs(TraceRules.Alignment(.65f)-.5f)<.001f,"partial support at angle threshold");
    Check(TraceRules.ProjectionDepth==.2f && TraceRules.DrawDistance==25,"shallow surface and distance budget");
    var depth276=new System.Collections.Generic.HashSet<float>();
    for(int i=0;i<16;i++){depth276.Add(TraceRules.Depth(i,true));depth276.Add(TraceRules.Depth(i,false));}
    Check(depth276.Count==32,"all spray and trail offsets distinct");
}
{
    var trail275=new MarkPool<object>(TraceRules.TrailLimit);
    var spray275=new MarkPool<object>(TraceRules.SprayLimit);
    trail275.Warm();spray275.Warm();
    var start275=trail275.Rent();
    for(int i=1;i<TraceRules.TrailLimit;i++) trail275.Rent();
    for(int i=0;i<TraceRules.SprayLimit*4;i++) spray275.Rent();
    Check(trail275.active.Count==1000 && spray275.active.Count==800 && ReferenceEquals(start275,trail275.active[0]),"3200 spray impacts leave 1000 trail marks intact");
    var splash275=spray275.active[0];
    for(int i=0;i<3001;i++) trail275.Rent();
    Check(ReferenceEquals(splash275,spray275.active[0]),"trail saturation preserves spray");
    Check(TraceRules.Depth(0,false)<TraceRules.Depth(0,true),"independent depth bands");
    Check(TraceRules.Fade(TraceRules.Age(0,180,true,true))==1,"even exposed marks survive three minutes of rain");
    float Smoothness(int stage,float edge)=>TraceRules.MinGloss+(TraceRules.MaxGloss-TraceRules.MinGloss)*
        TraceRules.FilmGloss(edge,0,0)*TraceRules.MaskWeight(stage);
    Check(Smoothness(0,0)>Smoothness(0,1) && Smoothness(0,1)>=.55f,"wet centre and dry edge");
    Check(Smoothness(0,0)<=.65f && Smoothness(3,0)<Smoothness(1,0),"fresh blood glossier than dry");
    Check(TraceRules.Tile(Print.Palm,-1,0)==14 && TraceRules.Tile(Print.Boot,-1,250)==15,"reserved contact prints");
    for(int style=0;style<4;style++)
        foreach(int age in new[]{0,15,40,70,293})
        {
            int tile=TraceRules.Tile(Print.Drop,style,age);
            Check(tile>=0 && tile<14 && tile%4==style,"blood atlas bounds and style");
        }
    bool valid275=true;
    for(int i=0;i<500;i++)
    {
        int seed=TraceRules.Seed(i,-i,.42f,20);
        valid275 &= TraceRules.Style(seed,true)>=2 && TraceRules.Style(seed,false)<2 && Math.Abs(TraceRules.Spin(seed,true))<=6;
    }
    Check(valid275,"directional smear selection and rotation bounds");
}
Check(TraceRules.TrailLimit==1000 && TraceRules.SprayLimit==800 && TraceRules.Lifetime==294,"long lived pool capacity");
Check(TraceRules.Fade(270)==1 && TraceRules.Fade(282)==.5f && TraceRules.Fade(294)==0,"last 24 seconds fade");
Check(TraceRules.Samples(.349f)==0 && TraceRules.Samples(.35f)==1 && TraceRules.Samples(.71f)==2,"minimum trail distance");
Check(TraceRules.Age(0,196,true,true)==TraceRules.Lifetime,"rain washes exposed stains");
{
    var variants274=new bool[4];
    for(int j274=0;j274<100;j274++)
    {
        int seed274=TraceRules.Seed(j274*.18f,0,-12,30);
        variants274[TraceRules.Style(seed274,j274%2==0)]=true;
    }
    Check(Array.TrueForAll(variants274,x=>x),"all four variants appear along a path");
    Check(TraceRules.Seed(.201f,1,2,0)==TraceRules.Seed(.202f,1,2,0),"stable spot rotation after sub-centimetre network jitter");
}
{
    int layers273=0;
    for(int k273=0;k273<16;k273++)
    {
        int slot273=TraceRules.NextDepth(layers273);
        Check(slot273==k273 && (k273==0 || TraceRules.Depth(k273,false)>TraceRules.Depth(k273-1,false)),"progressive stain offset "+k273);
        layers273|=1<<slot273;
    }
    Check(TraceRules.NextDepth(layers273)==-1 && TraceRules.Depth(500,true)<.009f,"saturated blood depth remains bounded");
    Check(TraceRules.NextDepth(layers273 ^ 32)==5,"reuse gap in overlapping marks");
}
Check(TraceRules.Samples(.01f)==0 && TraceRules.Samples(2)==0,"no trail on jitter or teleport");
Check(TraceRules.Step>=.35f,"sparse blood trail");
foreach(int fps272 in new[]{15,30,60,144})
{
    float carry272=0;
    int stamps272=0;
    for(int tick272=0;tick272<fps272;tick272++)
    {
        carry272+=8f/fps272;
        int n272=TraceRules.Samples(carry272);
        stamps272+=n272;
        carry272-=n272*TraceRules.Step;
    }
    Check(stamps272==22 && carry272<TraceRules.Step,"distance trail at "+fps272+" fps");
}
Check(TraceRules.JetSpeed(TraceRules.Pressure(.25f,120),false)>6 && TraceRules.JetSpeed(TraceRules.Pressure(0,120),false)>12,"continuous pressure between pulses");
Check(TraceRules.JetSpeed(TraceRules.Pressure(1.8f,120),false)<1,"jet returns to drip");
Check(SeverRules.Pulse(0,120)==1 && SeverRules.Pulse(.25f,120)==0 && SeverRules.Pulse(.5f,120)>.6f,"arterial pulse");
Check(SeverRules.Pulse(1.8f,180)==0 && SeverRules.Pulse(6,140)==0,"drip after burst");
Check(SeverRules.Drain(2,0)>SeverRules.Drain(1,0) && SeverRules.Drain(1,0)>SeverRules.Drain(1,3) && SeverRules.Drain(0,1)==0,"blood loss scales with wounds");
Check(SeverRules.Contact(0,false,false,1)==0 && SeverRules.Contact(0,true,false,1)==1,"only contacted hand stained");
Check(SeverRules.Contact(1,false,true,2)==0,"rinse palm");
Check(SeverRules.Masked(3,1) && !SeverRules.Masked(2,1) && !SeverRules.Masked(4,0),"masked surviving heavy blow");
var cutVector=SeverRules.Decode(SeverRules.Encode(new UnityEngine.Vector3{x=-.71f,y=.62f,z=float.NaN}));
Check(Math.Abs(cutVector.x+.71f)<.001f && Math.Abs(cutVector.y-.62f)<.001f && cutVector.z==0,"signed cut direction");
{
    var assembly=typeof(BreathSound).Assembly;
    foreach(var key in new[]{"Inhale1","Inhale2","Inhale3","Exhale1","Exhale2","Pant1","Pant2","Cough1","Cough2"})
    {
        using var stream=assembly.GetManifestResourceStream("LethalTrauma.Sounds."+key+".wav");
        var pcm=BreathSound.Read(stream);
        Check(pcm!=null && pcm.Length>BreathSound.Rate/3,"embedded mono PCM "+key);
        Check(Array.Exists(pcm!,x=>Math.Abs(x)>.2f) && Array.TrueForAll(pcm!,x=>float.IsFinite(x)&&Math.Abs(x)<.9f),"audible unclipped "+key);
        Check(pcm![0]==0 && pcm[^1]==0,"clean clip edges "+key);
        if(key.StartsWith("Inhale")) Check(pcm.Length>=BreathSound.Rate*Vitals.FillSeconds,"full breath "+key);
    }
    Check(BreathSound.Read(null)==null && BreathSound.Read(new System.IO.MemoryStream(new byte[50]))==null,"missing and invalid PCM are silent");
}
{
    int[] costs={60,8,14,20,12,30,16,35,120,50,75,45,40,110};
    for(int i=1;i<costs.Length;i++)
    {
        var item=(Supply)i;
        Check(MedicalKit.Accepts(item) && MedicalKit.Price(item)==costs[i] && MedicalKit.BasePounds(item)>0,
            "0.29 shop / "+MedicalKit.Name(item));
    }
    var expanded=new MedicalKit(88);
    var copy29=new MedicalKit(89);
    for(int i=0;i<4;i++) expanded.Replace(i,Supply.Empty,(Supply)(7+i));
    var code29=StockCode.Encode(expanded,Supply.Empty);
    copy29.Load(code29-4096);
    Check(StockCode.Valid(code29) && copy29[3]==Supply.Stretcher && copy29.Pack()==expanded.Pack() &&
        !StockCode.Valid(4096+65536+15),"extended case slots round trip and reject invalid IDs");
    Check(StockCode.Encode(null,Supply.Empty)==0 && !StockCode.Valid(0),"vanilla cargo unchanged");
    Check(StockCode.Valid(256) && StockCode.Valid(260) && !StockCode.Valid(261),"saved part range");
    Check(!StockCode.Valid(4096+7) && !StockCode.Valid(8192),"reject malformed cargo");
    var cargoKit=new MedicalKit(12);
    var restoredKit=new MedicalKit(15);
    int valid=0;
    for(int bits=0;bits<4096;bits++)
    {
        if(!StockCode.Valid(bits+4096)) continue;
        cargoKit.Load(bits);
        restoredKit.Load(StockCode.Encode(cargoKit,Supply.Empty)-4096);
        if(restoredKit.Pack()!=bits) throw new Exception("case persistence mismatch");
        valid++;
    }
    Check(valid==1296,"all four-slot combinations survive ID reassignment");
    foreach(Supply kind in Enum.GetValues<Supply>())
        if(MedicalKit.Accepts(kind)) Check(StockCode.Valid(StockCode.Encode(null,kind)),"save loose "+kind);
    Check(TraceRules.CanWipe(Report.LostRightArm,false) && !TraceRules.CanWipe(Report.LostRightArm,true),"one free hand wipes");
    Check(!TraceRules.CanWipe(Report.LostArms,false) && !TraceRules.CanWipe(Report.Down,false),"wipe requires consciousness and a hand");
    Check(!TraceRules.HasHand(Report.LostLeftArm,true) && TraceRules.HasHand(Report.LostLeftArm,false),"no print for absent arm");
    Check(TraceRules.Crawl(Report.Prone) && TraceRules.Crawl(Report.LostRightLeg),"both crawl modes leave palm prints");
    Check(TraceRules.Interval(Report.Heavy,true)<TraceRules.Interval(Report.Blood,true),"heavy bleeding shortens trail spacing");
    Check(TraceRules.Dry(0)==0 && TraceRules.Dry(40)==2 && TraceRules.Dry(70)==3,"blood darkens with age");
    Check(TraceRules.Age(0,10,true,true)>10 && TraceRules.Age(0,10,false,true)==10,"rain only removes exposed marks");
    Check(TraceRules.Soil(1,2,true,true,false)==0 && TraceRules.Soil(0,1,false,true,false)>0,"water cleans even during bleeding");
    Check(!TraceRules.Fresh(22,Print.Drop) && !TraceRules.Fresh(0,Print.Boot) && TraceRules.Fresh(1,Print.Palm),"shoe transfer and scent require fresh primary traces");
    var neck=new TraumaState();
    neck.Detail(Site.Neck,Lesion.Bruise);
    float mild=neck.BreathCost;
    neck.Detail(Site.Neck,Lesion.Fracture);
    Check(neck.BreathCost>mild && (neck.State()&Report.Internal)!=0,"severe neck injury changes breathing and circulation");
}
{
    var crawlTest=new TraumaState {Prone=true};
    float intact=crawlTest.Speed;
    crawlTest.Hit(Impact.Blow,30,true,20,20,0);
    float hurt=crawlTest.Speed;
    crawlTest.ApplyCare(Care.Arm);
    Check(hurt>0 && hurt<crawlTest.Speed && crawlTest.Speed<intact,"arm splint restores partial crawl support");
}
{
    float lateral=0,forwardInput=0;
    MotionRules.Stagger(ref lateral,ref forwardInput,1);
    Check(lateral==0 && forwardInput==0,"no drift at rest");
    forwardInput=1;
    MotionRules.Stagger(ref lateral,ref forwardInput,0);
    Check(lateral==0 && forwardInput==1,"normal walk after recovery");
    MotionRules.Stagger(ref lateral,ref forwardInput,1);
    Check(lateral<-.2f && forwardInput>.97f && Math.Abs(lateral*lateral+forwardInput*forwardInput-1)<.00001f,"lean follows movement without speed gain");
    lateral=0;forwardInput=-1;
    MotionRules.Stagger(ref lateral,ref forwardInput,.5f);
    Check(lateral<0 && lateral>-.06f && forwardInput<0,"backpedal follows lean");
}
Check(MotionRules.Torso("spine.003") && !MotionRules.Torso("spine.004") && !MotionRules.Torso("head"),"chest included without neck and helmet");
Check(MotionRules.Limp(Report.BrokenLL)==1 && MotionRules.Limp(Report.BrokenRL)==-1,"mirror limp across legs");
Check(MotionRules.Limp(TraumaState.SupportBit(Limb.LeftLeg)) is >0 and <1,"splint reduces gait asymmetry");
Check(MotionRules.Plant(.02f)==1 && MotionRules.Plant(.12f) is >0 and <1 && MotionRules.Plant(.23f)==0,"lifted boot clears floor");
Check(Math.Abs(MotionRules.Approach(MotionRules.Approach(0,1,6,.05f),1,6,.05f)-MotionRules.Approach(0,1,6,.1f))<.00001f,"inertia independent of update interval");
foreach(var side in new[]{Limb.LeftArm,Limb.RightArm})
{
    var runner=new TraumaState();
    runner.Sever(side);
    Check(runner.CanRun && runner.LostArms==1 && runner.Utility,"single arm sprint "+side);
    runner.Reset();
    Check((runner.State()&Report.LostArms)==0,"clear sleeve binding on respawn "+side);
}
Check(TraumaState.Grip(Report.None)==1 && TraumaState.Grip(Report.LostLeftArm)==1,"healthy right grip");
Check(TraumaState.Grip(Report.LostRightArm|Report.Blood|Report.LostLegs)==0,"left grip while crawling");
Check(TraumaState.Grip(Report.LostArms)==-1,"no grip with both arms missing");
Check(TraumaState.ShowProp(false,true,true) && !TraumaState.ShowProp(true,true,false)
    && TraumaState.ShowProp(false,true,true),"equip pocket re-equip");
Check(!TraumaState.ShowProp(false,true,false) && TraumaState.ShowProp(false,false,false),"slot transition and drop");
Check(Math.Abs(.456f+TraumaState.Support(.236f,.456f)-.239f)<.0001f,"ground torso above ship floor");
Check(TraumaState.Support(1,.8f)>0 && TraumaState.Support(0,20)>=-1.15f,"lift sunken torso and limit correction");
MedicalKit Stocked(ulong id)
{
    var k=new MedicalKit(id);
    for(int i=0;i<4;i++) k.Replace(i,Supply.Empty,i%2==0?Supply.Bandage:Supply.Splint);
    return k;
}
var empty=new MedicalKit(100);
Check(empty.Pack()==0 && empty.Pounds==0,"purchased bag contains no supplies");
Check(MedicalKit.Price(Supply.Empty)==60 && MedicalKit.Price(Supply.Bandage)==8,"shop prices");
foreach(var kind in new[]{Supply.Monitor,Supply.Oxygen,Supply.Relief,Supply.Splint,Supply.Bandage})
{
    var testBag=new MedicalKit(101);
    testBag.Replace(3,Supply.Empty,kind);
    empty.Load(testBag.Pack());
    Check(empty[3]==kind && empty.Pounds==.5f*MedicalKit.BasePounds(kind),"network slot and half weight "+kind);
}
{
    var stress=new Vitals();
    foreach(var (level,expected) in new[]{(0f,StressStage.Calm),(.199f,StressStage.Calm),(.20f,StressStage.Nervous),
        (.45f,StressStage.Afraid),(.70f,StressStage.Terrified),(.88f,StressStage.Panic),(1f,StressStage.Panic)})
    {
        stress.Pressure=level;
        Check(stress.Stage==expected,"stress boundary "+level);
    }
    stress.Reset();
    Check(stress.Surroundings(60,0,0,true,0)==0,"lit solitude stays calm");
    Check(stress.Surroundings(30,1,0,true,0)>.45f,"unlit isolation builds fear");
    stress.Fright(.55f);
    Check(stress.StressLevel==100,"witness impulse bounded");
    Check(stress.Surroundings(5,1,1,true,1,1,true)<.03f,"ship recovery");
    stress.Stress(15,.3f,0,false);
    Check(stress.Pulse>82 && stress.Pulse<87,"nervous pulse");
    stress.Reset();
    float pressure=stress.Surroundings(8,1,1,true,1);
    stress.Stress(2,pressure,0,false);
    Check(stress.Muffling>.6f && stress.Pulse>119,"panic hearing and heart");
    Vitals Cycle(float level,float release)
    {
        var subject=new Vitals { Pressure=level };
        for(int i=0;i<2;i++)
        {
            subject.Tick(3,false,false,false,false,18,0,0);
            subject.Tick(release,true,false,false,false,18,0,0,true);
            subject.Tick(.01f,false,false,false,false,18,0,0);
        }
        return subject;
    }
    Check(Cycle(.96f,.32f).Pressure<.88f,"slow controlled breathing eases panic");
    Check(Cycle(.96f,.8f).Pressure==.96f && Cycle(.76f,.8f).Pressure<.7f,"panic shortens the release window");
    Check(Cycle(.52f,.45f).Fog>Cycle(0,.45f).Fog,"fear increases condensation");
    var tense=new Vitals {Pressure=.71f};
    var calm=new Vitals();
    foreach(var subject in new[]{tense,calm}) subject.Tick(2,false,false,false,false,18,0,0);
    Check(tense.CO2>calm.CO2*1.3f && tense.LungAir==calm.LungAir,"accelerated carbon buildup");
    Check(pressure>.9f && stress.Surroundings(30,1,1,true,1)<=1,"bounded fear under repeated threat");
    Check(stress.Surroundings(8,0,0,false,0)<.03f,"regroup lowers fear");
    Check(BreathSound.BeatVolume(100,1)==0 && BreathSound.BeatVolume(200,0)==0,"pulse silent at rest or muted");
    Check(BreathSound.BeatVolume(180,1)==.24f && BreathSound.BeatVolume(175,.5f)==.12f,"bounded heartbeat volume");
    foreach(Breath kind in Enum.GetValues(typeof(Breath)))
    {
        int packed=BreathEvent.Pack(kind,1,.6f);
        bool severe=kind is Breath.Cough or Breath.Gasp or Breath.Choke or Breath.Panic;
        Check(Acoustics.Audible(packed,false)==(severe || kind==Breath.Pant) &&
            Acoustics.Audible(packed,true)==severe,"monster routing "+kind);
    }
    Check(!Acoustics.Audible(BreathEvent.Pack(Breath.Pant,.7f,1),false),"moderate exertion quiet");
    foreach(SuitCue cue in Enum.GetValues(typeof(SuitCue)))
    {
        Check(Acoustics.Cue(cue)==cue.ToString(),"suit cue "+cue);
    }
    byte weakVoice=Acoustics.Status(StressStage.Nervous,1,.749f);
    Check(Acoustics.Stage(weakVoice)==StressStage.Nervous && Acoustics.Voice(Report.Active,weakVoice)==.65f,"low oxygen preserves stage");
    Check(Acoustics.Voice(Report.Active,Acoustics.Status(StressStage.Calm,1,.75f))==0,"oxygen boundary");
    Check(Acoustics.Voice(Report.Active,Acoustics.Status(StressStage.Calm,.6f,1))==.65f,"blood loss voice");
    Check(Acoustics.Voice(Report.None,weakVoice)==0,"stale voice restored");
    var dsp=new VoiceFilter {Severity=.65f};
    var stereo=new float[4096];
    for(int i=0;i<stereo.Length;i+=2) stereo[i]=.6f;
    dsp.Process(stereo,2);
    Check(stereo[^2]>.1f && stereo[^2]<.3f && stereo[^1]==0,"weak voice independent channels");
    dsp.Severity=1;
    dsp.Process(stereo,2);
    Check(Array.TrueForAll(stereo,x=>x==0),"unconscious radio silent");
    dsp.Severity=0;
    Array.Fill(stereo,.5f);
    dsp.Process(stereo,2);
    Check(stereo[^1]==.5f,"voice bypass after wake");
    Check(RecoveryRules.Sensitivity(0)==10 && RecoveryRules.Sensitivity(23)==23,"read-only sensitivity fallback");
    Check(RecoveryRules.Gain(float.NaN,1,1)>=.15f && RecoveryRules.Gain(0,float.NaN,1)==1 &&
        RecoveryRules.Gain(1,1,float.NaN)==1,"finite look gain");
    Check(RecoveryRules.Volume(0,0,0,false)==.5f && RecoveryRules.Volume(0,.27f,0,false)==.27f,"restore listener");
    Check(RecoveryRules.Volume(0,0,10,false)==0 && RecoveryRules.Volume(0,0,0,true)==0,"respect explicit mute");
    Check(RecoveryRules.Cutoff(RecoveryRules.Mix(1,1,.01f,true))==22000 &&
        RecoveryRules.Mix(1,0,.01f,false)==0 && RecoveryRules.Mix(1,float.NaN,1,false)==0,"wake and stun restore filter");
    float damp=Acoustics.Hearing(0,1,.1f);
    Check(damp>0 && damp<1 && Acoustics.Hearing(damp,1,1)==1,"hearing fades");
    Check(Acoustics.Hearing(1,0,1)>.6f && Acoustics.Hearing(1,0,4)==0,"slow hearing recovery");
}
var body = new TraumaState();
Check(!body.Kit.Available && body.Kit.Count(Supply.Empty)==4, "no personal medical slots");
body.Equip(Stocked(1));
Care Treat(float dt, bool holding, bool ship)
{
    Care care = holding ? body.NextCare(ship) : Care.None;
    if (!body.Advance(care, dt)) return Care.None;
    Supply item = MedicalKit.Required(care);
    if (item != Supply.Empty && !body.Kit.Replace(body.Kit.Find(item), item, Supply.Empty))
        throw new Exception("No matching item");
    body.ApplyCare(care);
    return care;
}
Limb? Hit(Impact kind, int loss = 30) => body.Hit(kind, loss, false, 20, 25, 15);
Check(!body.Injured && body.CanRun && body.CanPickUp(3, true), "healthy");
Check(Hit(Impact.Fall, 19) == null && Hit(Impact.Blow, 24) == null && !body.Injured, "minor hits");
Check(Hit(Impact.Fall, 20) == Limb.RightLeg && body.Speed == .4f && !body.CanRun, "fall threshold");
Check(Hit(Impact.Fall) == Limb.LeftLeg && body.Speed == .18f, "second fall breaks other leg");
Check(Hit(Impact.Fall) == null && body.Legs == 2, "no extra legs");
Check(Treat(3f, true, false) == Care.None && body.Kit.Count(Supply.Splint) == 2, "no early consumption");
Treat(.5f, false, false);
Check(body.Progress == 0 && body.Kit.Count(Supply.Splint) == 2, "movement cancels aid");
Treat(3f, true, false);
Hit(Impact.None, 1);
Check(body.Progress == 0 && body.Kit.Count(Supply.Splint) == 2, "new damage cancels aid");
Check(Treat(4, true, false) == Care.Leg && body.Speed == .35f && !body.CanRun, "two legs and one splint");
Check(body.NextCare(false) == Care.Leg && body.Kit.Count(Supply.Splint) == 1, "second splint available");
Check(Treat(4, true, false) == Care.Leg && body.Speed == .55f && body.NextCare(false) == Care.None, "second leg splint improves gait");
Check(Treat(6, true, true) == Care.Ship && body.Speed == 1 && body.Kit.Count(Supply.Splint) == 0, "ship heals without restock");
body.Reset();
body.Equip(Stocked(1));
Check(body.Kit.Count(Supply.Splint) == 2 && body.Kit.Count(Supply.Bandage) == 2, "new physical case starts stocked");
Hit(Impact.Blow, 25);
Check(!body.CanHold(true) && body.CanPickUp(1, false) && !body.CanPickUp(2, false), "one arm capacity");
Hit(Impact.Blow);
Check(!body.CanPickUp(0, false), "no grab with both arms broken");
Check(Treat(4, true, false) == Care.Arm && body.CanPickUp(0, false) && !body.CanPickUp(1, false), "splinted arm permits one item");
Check(Treat(4, true, false) == Care.Arm && body.Capacity == 2 && !body.CanHold(true), "both arms supported");
body.Reset();
body.Equip(Stocked(1));
Hit(Impact.Wound, 14);
Check(!body.Injured, "minor cut");
body.Hit(Impact.Wound, 50, false, 20, 25, 0);
Check(!body.Injured, "bleeding disabled");
Hit(Impact.Wound, 15);
body.Circulate(5,false);
Check(body.Bleeding==1 && Math.Abs(body.Blood-.9825f)<.001f,"mild volume loss");
Hit(Impact.Wound,15);
body.Circulate(4,true);
Check(body.Bleeding==2 && Math.Abs(body.Blood-.9315f)<.001f,"heavy bleed on sprint");
Check(body.Circulate(60,false) && !body.Circulate(1,false) && body.Speed<1,"shock once");
body.Circulate(90,false);
Check(body.Blood==0 && body.Bleeding==2,"heavy bleeding does not clot");
var exertion=new Vitals();
exertion.Stress(5,0,0,true);
exertion.Stress(1,0,0,false);
Check(exertion.Debt>.5f && exertion.AirMultiplier>1,"breath debt persists after sprint");
exertion.Stress(40,0,0,false);
Check(exertion.Debt<.01f,"rest settles breathing");
exertion.KnockOut(Blackout.Bleeding,0,0,2);
Check(exertion.TimeLeft==23,"blood loss extends unconsciousness");
body.Reset();
Hit(Impact.Wound,15);
body.Circulate(61,false);
Check(body.Bleeding==0 && body.Blood>.78f,"small wound clots");
Check(TraumaState.Roll(Report.LostLeftLeg)==-10 && TraumaState.Roll(Report.LostRightLeg)==10 &&
 TraumaState.Roll(Report.LostLeftLeg|Report.LostLeftArm)==-18 &&
 TraumaState.Roll(Report.LostRightLeg|Report.LostRightArm)==18 && TraumaState.Roll(Report.LostLegs)==0,"support roll");
body.Reset();
body.Equip(Stocked(1));
Hit(Impact.Blow | Impact.Wound,25);
Hit(Impact.Fall);
Check(Treat(2, true, false) == Care.Bandage && body.Bleeding == 0 && body.Kit.Count(Supply.Bandage) == 1, "bandage has priority");
Check(body.NextCare(false) == Care.Leg && body.Kit.Count(Supply.Splint) == 2, "legs before arms");
Check(Treat(3, true, false) == Care.None && Treat(3, true, true) == Care.None && body.Injured, "switching to ship resets timer");
Check(Treat(3, true, true) == Care.Ship && !body.Injured, "ship clears all trauma");
body.Reset();
body.Equip(Stocked(1));
Hit(Impact.Fall);
Check(Treat(4, true, false) == Care.Leg && body.Speed == .7f, "one leg supported");
body.Reset();
body.Equip(Stocked(1));
Hit(Impact.Blow);
Check(Treat(4, true, false) == Care.Arm && body.Capacity == 3 && !body.CanHold(true), "one arm supported");

var splintFixture=new PlayerControllerB();
var splintHud=new SlotHud();
var lastFrame=HUDManager.Instance.itemSlotIconFrames[3].gameObject.AddComponent<CanvasGroup>();
lastFrame.alpha=.7f;
splintHud.Refresh(body,splintFixture);
Check(SlotHud.Visible(body,splintFixture,2) && !SlotHud.Visible(body,splintFixture,3) && lastFrame.alpha==0,"splint returns third pocket only");
splintHud.Clear();
Check(lastFrame.alpha==.7f && lastFrame.blocksRaycasts,"restore original HUD transparency and input");
{
    var z=new TraumaState();
    DamageContext.Current=default;
    Limb? Resolve(string src,int hp,Limb? zone=null)=>InjuryRules.Pick(z,CauseOfDeath.Bludgeoning,new DamageContext(src,zone),hp,50,new System.Random(77));
    Check(Resolve("Blade",1,Limb.LeftArm)==Limb.LeftArm && Resolve("Shot",25,Limb.RightLeg)==Limb.RightLeg,"targeted contacts");
    Check(Resolve("Shot",90)==null && Resolve("Blade",90,Limb.Head)==null && Resolve("Blade",0,Limb.LeftArm)==null,"no incidental sever");
    Check(Resolve("SandSpiderAI",39)==null && Resolve("SandSpiderAI",40) is Limb.LeftLeg or Limb.RightLeg,"leg threshold");
    Check(Resolve("ButlerEnemyAI",35) is Limb.LeftArm or Limb.RightArm,"arm preference");
    Check(Resolve("RedLocustBees",99)==null && Resolve("Blunt",99)==null,"safe sources");
    Check(z.Consecutive("ButlerEnemyAI",10,1)==10 && z.Consecutive("ButlerEnemyAI",10,5)==20 &&
        z.Consecutive("ButlerEnemyAI",10,7.1f)==10,"six second cumulative window");
    Check(z.Consecutive("BlobAI",35,8)==35 && z.Consecutive("BlobAI",35,9)==70,"distinct sources");
    z.Sever(Limb.LeftArm);
    Check(z.Consecutive("BlobAI",35,10)==35,"reset accumulation on loss");
    Check(Resolve("Blade",40,Limb.LeftArm)==null && z.Life.Missing==1,"missing zone not redirected");
    z.Reset();
    Check(z.Life.Missing==0,"reset injury multiplier");
}
{
    var eyes=new EyeAdaptation();
    void TickEyes(float light,int frames){for(int i=0;i<frames;i++) eyes.Update(1f/60,light,true);}
    TickEyes(.02f,90);Check(eyes.EV>=0 && eyes.EV<.05f,"soft dark entry");
    TickEyes(.02f,420);Check(eyes.EV>.87f && eyes.EV<=.9f,"dark adaptation");
    TickEyes(.8f,10);TickEyes(.03f,90);Check(eyes.EV>.87f && eyes.EV<=.9f,"isolated flare ignored");
    TickEyes(.8f,32);Check(eyes.Glare>.45f && eyes.EV<1,"pupil contracts on exit");
    TickEyes(.8f,360);Check(eyes.EV<.01f,"glare fades");
    float[] patch=new float[48];Array.Fill(patch,.02f);patch[1]=1;
    Check(Math.Abs(EyeAdaptation.Meter(patch)-.02f)<.001f,"small highlight ignored");
    Check(eyes.Sample(.02f)==.02f && eyes.Sample(1)==.02f && eyes.Sample(.02f)==.02f,"one bright readback cannot change adaptation");
    Check(eyes.Sample(.02f)==.02f && eyes.Sample(.9f)==.02f && eyes.Sample(.9f)==.9f,"sustained light passes temporal filter");
    eyes.Update(0,0,false);
    Check(eyes.Sample(.05f)==.05f,"discard previous camera samples on reset");
    TickEyes(.02f,480);
    for(int i=0;i<38;i++) eyes.Update(1f/60,.9f,true,0);
    Check(eyes.Glare==0 && eyes.EV<1,"glare comfort setting preserves dark adaptation");
    foreach(int hz in new[]{30,60,144})
    foreach(float level in new[]{.02f,.06f,.08f,.12f,.25f,.48f,.72f,.95f})
    {
        eyes=new EyeAdaptation();
        float lo=10,hi=-10,meter=level,rate=0;
        for(int i=0;i<30*hz;i++)
        {
            float prev=eyes.EV;
            if(i%Math.Max(1,(int)(.18f*hz))==0)
                meter=Math.Min(1,level*(float)Math.Pow(2,prev)+(i%3-1)*.003f);
            eyes.Update(1f/hz,meter,true);
            rate=Math.Max(rate,Math.Abs(eyes.EV-prev)*hz);
            if(i>=15*hz){lo=Math.Min(lo,eyes.EV);hi=Math.Max(hi,eyes.EV);}
        }
        Check(hi-lo<.005f && rate<1.61f && (level<.08f || hi==0),$"stable closed loop {hz}Hz {level}");
    }
    var heart=new Vitals();
    heart.Stress(6,0,0,true);Check(heart.Pulse>118,"sprint load");
    heart.Stress(7,0,0,true,18,14);Check(heart.Pulse>150,"weight and trauma");
    heart.Stress(1,0,0,false);Check(heart.Pulse>120,"gradual recovery");
}
{
    var breathGlass=new Vitals();
    breathGlass.Tick(.02f,true,false,false,false,18,0,0);
    breathGlass.Tick(.25f,false,false,false,false,18,0,0);
    Check(breathGlass.Fog>.25f,"single resting breath clouds glass");
    for(int n=0;n<6;n++) breathGlass.Tick(.05f,true,false,false,false,18,0,0);
    Check(breathGlass.Fog<.5f,"taps cannot stack condensation without limit");
    breathGlass.WipeGlass();
    breathGlass.Tick(.9f,true,false,false,false,18,0,0);
    breathGlass.Tick(.5f,false,false,false,false,18,0,0);
    Check(breathGlass.Fog>0,"outer wipe preserves breath condensation");
    breathGlass.Pulse=86;
    breathGlass.Tick(1,false,false,false,false,18,0,0);
    Check(breathGlass.Fog<.5f,"rest allows moisture to fade");
    breathGlass.Tick(.1f,false,false,false,true,18,0,0);
    Check(breathGlass.Fog==0,"submerged glass clears");
    var helmet=new Vitals();
    helmet.ImpactMark(14);
    Check(helmet.Scuffs==0,"minor hit leaves visor clean");
    helmet.ImpactMark(60);
    Check(helmet.Scuffs>.5f,"damage accumulates");
    helmet.Pulse=180;
    helmet.Tick(3,false,false,true,false,18,0,0);
    Check(helmet.Fog==0,"sprint alone does not fog visor");
    helmet.Tick(.6f,true,false,true,false,18,0,0,true);
    helmet.Tick(.3f,false,false,true,false,18,0,0);
    Check(helmet.Fog>.5f && helmet.AirGauge.Length==10,"exhale fogs visor and gauge responds");
    float peak=TraceRules.Condensation(.5f,.12f,1);
    float dark=0;
    for(int i=0;i<24;i++) dark=GlassRules.BlackoutStep(dark,true,1f/60);
    Check(dark==1 && GlassRules.Exposure(.9f,1,dark)==-9,"blackout overrides glare");
    for(int i=0;i<36;i++) dark=GlassRules.BlackoutStep(dark,false,1f/60);
    Check(dark==0 && GlassRules.Exposure(20,0,dark)==.9f && GlassRules.FogOpacity(float.NaN)==0,"recovery bounds");
    Check(GlassRules.FogOpacity(0)==0 && GlassRules.FogOpacity(.5f)>0 &&
        GlassRules.FogOpacity(2)==GlassRules.FogOpacity(1) && GlassRules.FogOpacity(1)>.1f && peak*GlassRules.FogOpacity(1)<.065f,
        "stronger condensation remains translucent");
    Check(peak<=.35f && peak>=.15f && peak-TraceRules.Condensation(.5f,.12f,0)<.01f,"condensation has low opacity and fine grain");
    bool smooth=true;
    for(int i=1;i<=560;i++)
    {
        float a=TraceRules.Condensation(.5f,.12f+i*.001f,1);
        smooth &= a>=0 && a<=peak && peak-a<.003f;
        peak=a;
    }
    Check(TraceRules.Condensation(.5f,.5f,1)==0 && TraceRules.Condensation(.5f,.41f,1)==0,"VIS-04 clear reticle at maximum condensation");
    Check(smooth && peak<.00001f,"condensation fades smoothly to clear glass");
    float beforeWipe=helmet.Fog;
        helmet.WipeGlass();
    Check(helmet.Fog==beforeWipe && helmet.Scuffs>.5f,"wiping leaves internal moisture and scratches");
    helmet.Tick(1.9f,false,false,true,false,18,0,0);
    Check(helmet.Fog>0,"exertion still fogs wiped glass");
    helmet.Tick(.4f,true,false,true,false,18,0,0,true);
    helmet.Tick(.6f,false,false,true,false,18,0,0);
    Check(helmet.Fog>0,"breathing fogs the glass again");
    helmet.Pulse=72;
    helmet.Tick(10,false,false,false,false,18,0,0);
    Check(helmet.Fog<.05f,"rest clears mist");
    helmet.Reset();
    Check(helmet.Scuffs==0 && helmet.Fog==0 && helmet.Precision.Contains("72 BPM"),"fresh visor and accessible vital signs");
    var meter=new EyeAdaptation();
    meter.Update(.08f,float.NaN,true);
    Check(meter.EV==0,"invalid sample ignored");
}
{
    var warning=new Vitals();
    warning.Circulation(.48f,.01f,false);
    Check(warning.Struggle>0 && warning.Collapse==0 && warning.Tunnel(1)>warning.Tunnel(0),"shock follows beat before buckling");
    warning.Circulation(.46f,.01f,false);
    Check(warning.Collapse>0 && warning.Panic==0,"shock collapse independent of air");
    warning.Circulation(.46f,0,false);
    Check(warning.Collapse==0 && warning.Struggle==0,"stopping blood loss releases controls");
    warning.Reset();
    bool Step(float dt,bool tap=false,bool hold=false)=>warning.Tick(dt,tap,false,false,false,18,0,0,hold);
    Step(18);
    Step(.9f);
    float narrow=warning.Tunnel(0);
    Step(.11f);
    Check(warning.Tunnel(0)>narrow,"missed breath tightens tunnel");
    int snaps=0;
    bool retreat=false;
    for(int i=0;i<650;i++)
    {
        float before=warning.Struggle;
        Step(.01f);
        bool opening=warning.Struggle<before;
        if(opening && !retreat) snaps++;
        retreat=opening;
    }
    Check(snaps==3 && warning.Collapse>.99f && !warning.Down,"three eyelid retreats then collapse");
    Check(Step(.02f,true) && warning.Shallow && warning.Air<.25f && warning.Collapse==0,"last shallow breath unlocks movement");
    warning.Reset();
    Step(11);
    float beforeFill=warning.LungAir;
    Check(Step(.55f,true,true) && warning.Inhaling && warning.LungAir>beforeFill,"Q fills lungs immediately");
    Check(!Step(1,false,true) && warning.Holding && warning.LungAir==1,"full lungs start the hold");
    Check(!Step(.01f) && warning.Rhythm==Breath.Exhale && !warning.Holding,"release starts expiration");
    Check(Step(.02f,true) && !warning.GaspStarted,"new press does not cause a cooldown cough");
    warning.Reset();
    Check(warning.Gasp==0 && warning.Relief==0 && warning.Distress==0,"reset clears warning cues");
}
{
    var model=new TraumaState();
    var gas=model.Life;
    var events=new System.Collections.Generic.List<Breath>();
    gas.RespiratoryEvent=data=>events.Add(BreathEvent.Kind(data));
    bool Advance(float dt,bool press=false,bool key=false,bool sprint=false)=>
        gas.Tick(dt,press,false,sprint,false,18,0,0,key);
    Advance(12);
    Check(gas.LungAir<.34f && gas.SpO2>.98f && gas.CO2>.45f,"diffusion keeps blood oxygenated while air drops");
    Check(Medicine.Readout(Supply.Monitor,model.Monitor,Report.Active,default).Contains("SpO2 100%"),"monitor reports blood saturation independently");
    float airBefore=gas.LungAir;
    Check(Advance(.005f,true,true) && events.Count==1 && events[0]==Breath.Inhale,"press sounds before the next gas step");
    Advance(.395f,false,true);
    Check(gas.Inhaling && !gas.Holding && Math.Abs(gas.LungAir-airBefore-.25f)<.001f &&
        gas.Chest>0 && gas.Fog==0,"air rises continuously without fog");
    Advance(.7f,false,true);
    Check(gas.Holding && gas.LungAir==1 && events.Count==2 && events[1]==Breath.Hold,"full lungs silence the inhale");
    float tension=gas.Tension;
    Advance(4,false,true);
    Check(gas.Tension>tension && gas.CO2>0 && gas.LungAir==1 && events.Count==2,"silent hold builds tension");
    Advance(.001f);
    Check(!gas.Holding && gas.Rhythm==Breath.Exhale && gas.Fog>.3f && events.Count==3,"release immediately exhales and fogs the visor");
    Advance(.4f);
    Check(gas.Chest<.5f && gas.Fog>.5f && events.Count==3,"expiration lowers chest without a second breath");

    float Expiration(float duration,float hold)
    {
        gas.Reset();
        gas.SyncWater(.25f);
        int packet=0;
        gas.RespiratoryEvent=data=>packet=data;
        Advance(duration,true,true);
        if(hold>0) Advance(hold,false,true);
        float air=gas.LungAir;
        Advance(.01f);
        Check(BreathEvent.Kind(packet)==Breath.Exhale && gas.LungAir<=air,"release never adds air");
        return BreathEvent.Force(packet);
    }
    float brief=Expiration(.2f,0),longer=Expiration(.8f,0);
    Check(brief<longer && Expiration(1.2f,0)==Expiration(1.2f,8),"exhale scales only with inhalation time");
    Check(BreathSound.Expiration(brief)<BreathSound.Expiration(longer),"audio matches manual phases");
    gas.RespiratoryEvent=data=>events.Add(BreathEvent.Kind(data));
    foreach(bool sprint in new[]{false,true})
    {
        gas.Reset();
        events.Clear();
        gas.SyncWater(0);
        Advance(1.6f,true,true,sprint);
        Advance(sprint?9.99f:19.99f,false,true,sprint);
        Check(gas.Holding && gas.Tension>.99f && events.Count==2,"hold lasts until deadline "+sprint);
        Advance(.01f,false,true,sprint);
        Check(!gas.Holding && gas.Rhythm==Breath.Cough && gas.GaspStarted && events.Count==3,"cough exactly at deadline "+sprint);
        Advance(1,false,true);
        Advance(.1f);
        Check(events.Count==3 && Advance(.1f,true,true) && gas.Inhaling,"cough requires release and a fresh press");
    }
    gas.Reset();
    Advance(10,true,true);
    Advance(5,false,true,true);
    Check(gas.Rhythm==Breath.Cough,"switching to sprint preserves spent hold time");
    gas.Reset();
    events.Clear();
    Advance(22);
    Check(gas.SpO2<.75f && events.Contains(Breath.Gasp) && gas.LungAir>0,"critical hypoxia triggers a reflex gasp");
    gas.Oxygen(true);
    Check(gas.SpO2>=.94f && gas.LungAir==1 && gas.OxygenActive && gas.CO2==0,"mask restores oxygen and clears CO2");
    Advance(5);
    Check(gas.OxygenActive && gas.LungAir>.86f,"mask supports diffusion for longer than reserve");
    Advance(3.1f);
    Check(!gas.OxygenActive,"mask expires");
    gas.Reset();
    gas.Irritant=true;
    Advance(.5f);
    Check(gas.Rhythm==Breath.Cough && gas.GaspStarted && gas.Fog>0,"airway irritant provokes cough");
    gas.Reset();
    gas.Aspiration=true;
    Advance(2.5f);
    Check(gas.Rhythm==Breath.Choke && gas.GaspStarted,"blood aspiration causes choking");
    gas.Reset();
    events.Clear();
    gas.Load=.8f;
    Advance(2);
    Check(events.Count==0,"heavy carry does not trigger a breath");
    gas.Reset();
    gas.Stress(5,1,0,false);
    Advance(4);
    Check(events.Count==0,"fear does not trigger a breath");
    gas.Reset();
    Advance(13.5f);
    var chunked=new Vitals();
    for(int i=0;i<540;i++) chunked.Tick(.025f,false,false,false,false,18,0,0);
    Check(chunked.LungAir==gas.LungAir && chunked.SpO2==gas.SpO2 && chunked.CO2==gas.CO2,"fixed gas tick is independent of frame partition");
    foreach(var kind in Enum.GetValues<Breath>())
    {
        int packedBreath=BreathEvent.Pack(kind,.72f,.42f);
        Check(BreathEvent.Valid(packedBreath) && BreathEvent.Kind(packedBreath)==kind &&
            Math.Abs(BreathEvent.Force(packedBreath)-.72f)<.034f &&
            Math.Abs(BreathEvent.Volume(packedBreath)-.42f)<.002f,"breath packet round trip "+kind);
        if(kind>=Breath.Hold) continue;
        Check(BreathSound.Cue(kind)!="","recorded respiratory cue "+kind);
    }
    Check(!BreathEvent.Valid(15) && !BreathEvent.Valid(-1) && !BreathEvent.Valid(65536),"reject invalid respiratory events");
}
var life = new Vitals();
bool Breathe(float dt, bool inhale=false, bool run=false, bool water=false, bool key=false)
    => life.Tick(dt, inhale, false, run, water, 18f, 0, 0, key);
Breathe(6);
Check(!life.EyesClosed, "no idle blink");
life.Tick(.01f,false,true,false,false,18,0,0);
Check(life.EyesClosed,"manual blink");
Breathe(.05f);
Check(life.Lid == 1, "fully closed eye interval");
Breathe(.07f);
Check(!life.EyesClosed && life.Lid == 0, "lids reopen");
float atRest = life.Air;
life.Reset();
Breathe(6.5f,run:true);
Check(life.Air < atRest, "exertion consumes air faster");
Check(!Breathe(1,inhale:true,water:true), "no underwater breath");
life.SyncWater(.22f);
Check(!Breathe(.5f,true,false,true) && life.Air==.22f,"native drowning clock is the only underwater drain");
Breathe(.2f,true,key:true);
float beforeDive=life.Air;
Breathe(.1f,water:true,key:true);
Check(life.Rhythm==Breath.Release && life.Air==beforeDive && !life.Inhaling,"submersion interrupts a manual inhale without an exhale");
Check(Breathe(.1f,inhale:true) && Breathe(.1f,inhale:true), "each press starts an inhale");
life.Reset();
Breathe(18f);
Check(!life.Down && life.Hypoxia==0,"empty air starts grace at zero");
Breathe(7.9f);
Check(!life.Down && life.Hypoxia>.98f,"still conscious just before deadline");
Check(Breathe(.03f,true,key:true) && life.Hypoxia==0 && !life.Down,"Q cancels hypoxia");
Check(life.HeadTilt>.97f,"inhaling preserves initial camera tilt");
Breathe(.34f,key:true);
Check(life.HeadTilt>.45f && life.HeadTilt<.55f,"head recovers smoothly");
Breathe(.35f,key:true);
Check(life.HeadTilt==0,"camera returns to neutral");
Check(BreathSound.Cue(Breath.Hold)=="" && BreathSound.Cue(Breath.Release)=="","hold and stop are silent");
life.Reset();
Breathe(22f);
Check(!life.Down && System.Math.Abs(life.Hypoxia-.5f)<.001f,"only time beyond depletion darkens vision");
Breathe(4f);
Check(life.Down && life.Cause == Blackout.Air && life.TimeLeft == 18f, "air blackout lasts 18 seconds");
Breathe(1);
Check(life.Down && life.Air>.15f && life.Rhythm==Breath.Exhale,"automatic breathing during blackout");
Breathe(17f);
Check(!life.Down && life.Air >= .7f, "unconscious breathing prevents infinite loop");
life.Reset();
Breathe(14f);
Check(!life.Down && life.Air < .23f && life.Rhythm==Breath.Release, "no automatic breathing at low reserve");
life.Reset();
life.KnockOut(Blackout.Fall, 40, 0, 0);
Check(life.TimeLeft==18,"base duration");
life.Reset();life.Missing=2;
life.KnockOut(Blackout.Blast,40,0,0);
Check(life.TimeLeft==24,"two missing limbs add six seconds");
life.Reset();life.Missing=4;
life.KnockOut(Blackout.Blast,100,4,2);
Check(life.TimeLeft==30,"four missing limbs add twelve seconds");
life.Reset();life.Stress(5,1,1,false);
Check(life.Pulse>150 && life.AirMultiplier>1.6f,"fear raises adrenaline, pulse and oxygen demand");
Breathe(2.4f);
Check(!life.EyesClosed && life.Air<.96f && life.Rhythm==Breath.Release,"steady light does not cause blinking");
life.Stress(45,0,0,false);
Check(life.Pulse<75 && life.AirMultiplier==1,"pulse recovers at rest");
life.Reset();
var bag = Stocked(2);
Check(bag.Pounds == 6 && MedicalKit.BasePounds(Supply.Bandage)==2 && MedicalKit.BasePounds(Supply.Splint)==4, "initial 12 lb reduce to 6 lb");
Check(!bag.Replace(0,Supply.Bandage,(Supply)14), "unrecognized supply rejected");
var originalStock = bag.Pack();
bag.Load(255);
Check(bag.Pack()==originalStock, "bad encoded stock rejected");
Check(CaseMenu.Cell(59,78)==0 && CaseMenu.Cell(251,78)==1 && CaseMenu.Cell(59,260)==2 && CaseMenu.Cell(251,260)==3, "all 2x2 click targets");
Check(CaseMenu.Cell(210,140)==-1 && CaseMenu.Cell(50,193)==-1 && CaseMenu.Cell(400,370)==-1, "grid gaps and footer do not target items");
Check(bag.Count(Supply.Bandage) == 2 && bag.Count(Supply.Splint) == 2, "four stocked medical slots");
bag.Cycle();
Check(bag.Choose(Report.Active | Report.Leg | Report.Blood, false, false) == Care.Leg, "explicit splint priority");
Check(bag.Choose(Report.Active | Report.Down | Report.Blood, false, true) == Care.Bandage, "bleeding unconscious teammate treated first");
Check(!bag.Replace(-1,Supply.Empty,Supply.Bandage) && !bag.Replace(4,Supply.Empty,Supply.Splint), "no out-of-range items");

// Apply Harmony to a small stand-in to test hook signatures, owner isolation, key logic and cleanup.
var plugin = new Plugin();
void Call(string name) =>
    typeof(Plugin).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(plugin, null);
var local = new PlayerControllerB { isSprinting = true };
var other = new PlayerControllerB { isSprinting = true, actualClientId = 15 };
var round = StartOfRound.Instance;
World.players[0] = local;
World.players[15] = other;
GrabbableObject Example(ulong id, string name = "Medkit")
{
    var obj = new GrabbableObject { NetworkObjectId = id, IsSpawned = true };
    obj.itemProperties.itemName = name;
    World.items[id] = obj;
    return obj;
}
void Hold(PlayerControllerB player, GrabbableObject? obj)
{
    if (player.currentlyHeldObjectServer != null) player.currentlyHeldObjectServer.playerHeldBy = null;
    player.currentlyHeldObjectServer = obj;
    player.isHoldingObject = obj != null;
    if (obj != null) obj.playerHeldBy = player;
}
var originalKit = Example(11);
var secondKit = Example(12, "First-aid kit");
var patientKit = Example(13, "Аптечка");
void Tick(float t = .02f)
{
    int steps = (int)Math.Ceiling(t/.0625f);
    Time.deltaTime = t/steps;
    for (int i=0; i<steps; i++) { Time.time += Time.deltaTime; Call("Update"); Call("RenderFrame"); }
}
Call("Awake");
Check(plugin.enabled, "Harmony installation on fixture");
GameNetworkManager.Instance.localPlayerController = local;
Tick();
Check(plugin.Storage.Catalog(round) == null, "wait for the game to populate its item list");
round.allItemsList.itemsList.Add(new Item { itemName = "Battery" });
Tick();
Check(plugin.Logger.entries[^1].Contains("no match") && plugin.Logger.entries[^1].Contains("v711"), "fallback with runtime game version logged");
var localizedItem = Example(91, "Botiquín");
localizedItem.itemProperties.spawnPrefab = new GameObject { name = "FirstAidKit" };
localizedItem.itemProperties.itemId = 754;
round.allItemsList.itemsList.Add(localizedItem.itemProperties);
round.allItemsList.itemsList.Add(new Item { itemName = "Medkit", itemId = 755,
    spawnPrefab = new GameObject { component = new BeltBagItem() } });
Tick();
Check(plugin.Logger.entries[^1].Contains("Botiquín (id754)") && !plugin.Logger.entries[^1].Contains("id755"),
    "scan finds late localized prefab, ignores ordinary Belt Bag");
Check(plugin.Storage.Native(localizedItem) && !plugin.Storage.Native(new BeltBagItem { itemProperties = localizedItem.itemProperties }),
    "runtime name detection and Belt Bag opt-in agree");
int logCount = plugin.Logger.entries.Count;
Tick();
Check(plugin.Logger.entries.Count == logCount && plugin.Storage.Get(localizedItem) == null, "catalog inspection neither spams logs nor issues stock");
other.DamagePlayer(40, cause: CauseOfDeath.Gravity);
local.DamagePlayer(0, cause: CauseOfDeath.Gravity);
Check(!plugin.Body.Injured, "remote and zero damage ignored");
local.DamagePlayer(20, cause: CauseOfDeath.Drowning);
Check(!plugin.Body.Injured, "non-physical damage");
local.DamagePlayer(20, fall: true);
local.Update();
local.Jump_performed();
Check(local.velocity == 2 && local.jumps == 0 && local.movementSpeed == 5 && local.sprintMultiplier == 2, "walk scaling and sprint/jump restriction");
Check(!local.isSprinting && !local.playerBodyAnimator.running, "broken leg stops sprint animation and stamina drain before LateUpdate");
other.Update();
other.Jump_performed();
Check(other.isSprinting && other.playerBodyAnimator.running, "remote sprint flag untouched");
Check(other.velocity == 10 && other.jumps == 1, "other player unaffected");
local.isHoldingObject = local.twoHanded = true;
local.currentlyHeldObjectServer = new();
local.DamagePlayer(30, cause: CauseOfDeath.Mauling);
Tick();
Check(plugin.Body.Arms == 1 && plugin.Body.Bleeding == 2 && local.drops == 1, "compound damage, drop held cargo");
var inventoryHud=HUDManager.Instance;
bool HiddenIcon(Component c)=>c.gameObject.group?.alpha==0;
bool HiddenSlot(int i)=>HiddenIcon(inventoryHud.itemSlotIconFrames[i]) && HiddenIcon(inventoryHud.itemSlotIcons[i]);
Check(!HiddenSlot(0) && !HiddenSlot(1) && HiddenSlot(2) && HiddenSlot(3),"fracture hides last two frames and icons");
Check(local.NextItemSlot(false)==1,"scroll bypasses hidden empty fracture slots");
local.ItemSlots[3]=new();
Call("RenderFrame");
Check(!HiddenSlot(0) && HiddenSlot(1) && HiddenSlot(2) && !HiddenSlot(3),"fracture preserves occupied pocket at high index");
local.ItemSlots[3]=null;
Call("RenderFrame");
var heavy = new GrabbableObject { itemProperties = new Item { twoHanded = true } };
Check(local.FirstEmptyItemSlot(heavy) == -1 && other.FirstEmptyItemSlot(heavy) == 0, "heavy grab restricted locally");
local.ItemSlots[0] = new();
Check(local.FirstEmptyItemSlot(new()) == 1, "light grab allowed");
local.ItemSlots[1] = originalKit;
void Seed(GrabbableObject g)
{
    plugin.Storage.Mount(g).Load(Stocked(g.NetworkObjectId).Pack());
}
ulong nextMedical=6000;
GrabbableObject Give(PlayerControllerB who,Supply kind)
{
    var g=Example(nextMedical++,kind.ToString());
    plugin.Delivery(g.NetworkObjectId,kind,default);
    Hold(who,g);
    return g;
}
Seed(originalKit);
Hold(local,originalKit);
Check(local.FirstEmptyItemSlot(new()) == -1 && local.ItemSlots.Length == 4, "pickup cap preserves inventory");
Tick(5);
Check(local.health == 30 && plugin.Body.Blood<1 && plugin.Body.Legs == 1 && plugin.Body.Arms == 1, "blood independent of health");
var keys = Keyboard.current;
keys[Key.R].isPressed = true;
Tick();
Call("OnGUI");
Check(GUI.labels >= 9, "HUD opens");
Visor.simulateNative=true;
Call("RenderFrame");
GUI.labels=0;
Call("OnGUI");
Check(Visor.MenuVisible && GUI.labels==0,"native inspection suppresses duplicate overlay");
Visor.simulateNative=false;
GUI.labels = 0;
local.inTerminalMenu = true;
keys[Key.J].isPressed = true;
float terminalAir=plugin.Body.Life.Air;
Tick(2);
Check(plugin.Body.Life.Air<terminalAir && !plugin.Body.Life.Inhaling,"terminal does not trigger a breath");
Call("OnGUI");
Check(GUI.labels == 0 && plugin.Body.Kit.Count(Supply.Bandage) == 2, "no UI or treatment in terminal");
local.inTerminalMenu = false;
Tick(2);
Check(plugin.Body.Kit.Count(Supply.Bandage) == 2, "terminal key cannot start aid");
keys[Key.J].isPressed = false;
Tick();
keys[Key.J].isPressed=true;
Tick(2.2f);
Check(plugin.Body.Kit.Pounds==6 && plugin.Body.Bleeding>0,"J cannot use bag supplies");
keys[Key.J].isPressed=false;
{
    var pen38=Give(local,Supply.Epinephrine);
    local.ActivateItem_performed();
    Tick(.4f);plugin.ReleaseSupply(local);Tick();
    Check(pen38.IsSpawned && !plugin.Body.Life.Stimulated,"cancel injection retains unit");
    local.ActivateItem_performed();Tick(plugin.Body.Duration+.1f);
    Check(!pen38.IsSpawned && plugin.Body.Life.Stimulated,"self injection consumes one device");
    plugin.Body.Life.Reset(); Tick();
}
var heldBandage=Give(local,Supply.Bandage);
local.thisController.velocity=new Vector3{x=1};
local.ActivateItem_performed();
Tick(.3f);
Check(heldBandage.IsSpawned && plugin.Body.Treatment==Care.None,"moving cancels dressing");
local.thisController.velocity=default;
keys[Key.Q].wasPressedThisFrame=keys[Key.Q].isPressed=true;
Tick();
keys[Key.Q].wasPressedThisFrame=false;
Tick(1.6f);
keys[Key.Q].isPressed=false;
Tick();
local.ActivateItem_performed();
Tick(2);
Check(heldBandage.IsSpawned && plugin.Body.Progress>.75f && plugin.Body.Progress<1,"injured arm delays physical dressing");
Tick(.65f);
Check(!heldBandage.IsSpawned && plugin.Body.Bleeding==1,"sterile dressing slows heavy bleeding");
Tick();
var secondDressing=Give(local,Supply.Bandage);
local.ActivateItem_performed();
Tick(.4f);
local.ActivateItem_canceled();
Tick(2.6f);
Check(plugin.Body.Treatment==Care.None && secondDressing.IsSpawned && plugin.Body.Bleeding==1,
    "releasing LMB cancels without spending a dressing");
local.ActivateItem_performed();
Tick(2.7f);
Check(!secondDressing.IsSpawned && plugin.Body.Bleeding==0,"second dressing finishes treatment");
keys[Key.Q].wasPressedThisFrame=keys[Key.Q].isPressed=true;
Tick(.6f);
keys[Key.Q].wasPressedThisFrame=keys[Key.Q].isPressed=false;
Tick();
Hold(local,originalKit);
Tick();
local.isInHangarShipRoom = true;
keys[Key.J].isPressed = true;
int hp = local.health;
Tick(6);
local.isSprinting = true;
local.Update();
local.Jump_performed();
Check(local.velocity == 10 && local.jumps == 1 && local.health == hp && !plugin.Body.Injured, "ship returns control, not HP");
local.isSprinting = false;
local.isInHangarShipRoom = false;
keys[Key.J].isPressed = false;
round.shipIsLeaving = true;
Tick();
Check(!plugin.Body.Kit.Available && !plugin.Body.Injured, "departure detaches the case");
round.shipIsLeaving = false;
Tick();
Check(plugin.Body.Kit.Count(Supply.Bandage) == 2, "same case keeps contents between landings");
Hold(local, null);
local.ItemSlots[1] = null;
Tick();
var spring = new SpringManAI();
Check(spring.PlayerHasHorizontalLOS(local) && spring.DoAIInterval(local), "open eyes retain ordinary sight");
keys[Key.V].wasPressedThisFrame = true;
Tick();
keys[Key.V].wasPressedThisFrame = false;
Check(!spring.PlayerHasHorizontalLOS(local) && !spring.Update(local), "blink masks both Coil-Head sight paths");
Check(spring.PlayerHasHorizontalLOS(other) && spring.Update(other), "second observer remains visible");
Check(local.HasLineOfSightToPosition(), "other enemies unaffected");
try { spring.OnCollideWithPlayer(); } catch (Exception) {}
Check(SpringScope.Depth == 0, "nested observer scope cleaned after exception");
Tick(.5f);
Check(spring.PlayerHasHorizontalLOS(local) && spring.Update(local), "sight restored after blink");
float air = plugin.Body.Life.Air;
int beforeNoise=Effects.whispers;
keys[Key.Q].wasPressedThisFrame = true;
Tick();
keys[Key.Q].wasPressedThisFrame = false;
Check(plugin.Body.Life.Air > air, "manual breath");
Check(Effects.whispers==beforeNoise,"manual inhale stays private");
local.health = 100;
local.DamagePlayer(46, cause: CauseOfDeath.Blast);
Tick();
Check(plugin.Body.Life.Down && plugin.Body.Life.Cause == Blackout.Blast && Effects.echo, "trauma blackout and audio effects");
local.disableInteract = true;
local.Update();
local.Jump_performed();
local.Interact_performed();
Check(local.velocity == 0 && local.interacts == 0 && local.jumps == 1 && local.FirstEmptyItemSlot() == -1,
    "unconscious player cannot move, jump, interact or grab");
Check(!local.disableMoveInput && local.disableInteract, "no persistent input changes");
Check(!spring.PlayerHasHorizontalLOS(local) && !spring.Update(local), "unconscious player does not watch");
GUI.labels = GUI.boxes = 0;
Call("OnGUI");
Check(GUI.labels == 4 && GUI.boxes == 1, "one post-HDRP blackout behind status and cause");
Tick(plugin.Body.Life.TimeLeft + .1f);
local.Update();
local.Interact_performed();
Check(!plugin.Body.Life.Down && !Effects.echo && local.velocity > 0 && local.velocity < 5 && local.interacts == 1, "waking restores hearing and controls");
Tick(3.1f);
Check(plugin.Body.Life.Recovery==0,"coordination fully returns");
round.shipIsLeaving = true;
Tick();
round.shipIsLeaving = false;
local.health = 100;
local.disableInteract = false;
Tick();
{
    Check(ContactBlood.Hit(.30f,-.5f,.01f) && !ContactBlood.Hit(.31f,-.5f,.01f),"spray radius 55 cm");
    Check(!ContactBlood.Hit(.01f,-.25f,1) && !ContactBlood.Hit(.01f,-1,-1),"reject rear and outgoing spray");
    float lip=.445f-ContactBlood.GlassDrop(.58f);
    Check(lip>0 && lip*lip+.20f*.20f<.35f*.35f,"lower visor reaches nearby floor during crawl");
    Check(ContactBlood.Ground(true,false,.58f) && !ContactBlood.Ground(true,false,.57f)
        && !ContactBlood.Ground(false,false,1) && ContactBlood.Ground(false,true,0),"face down or collapsed ground contact");
    Check(ContactBlood.Freshness(-1)==1 && ContactBlood.Freshness(30)==.75f &&
        ContactBlood.Freshness(90)==.25f && ContactBlood.Freshness(121)==0,"two minute blood freshness");
    var marks=new ContactBlood();
    marks.Stain(ref marks.Torso,.4f,1);
    marks.Stain(ref marks.Left,.4f,.20f);
    Check(marks.Visor==0 && marks.Left<.02f && marks.Torso==.4f,"dry contact is faint and suit does not stain visor");
    marks.Age(60,false);
    Check(marks.Torso==.4f && marks.Fresh==.5f,"stains dry without washing away");
    marks.Age(1,true);
    Check(marks.Packed==0,"washed suit sends clean mask");
    const ulong packed=0xFFEE76312901UL;
    Check(ContactBlood.From(packed).Packed==packed,"six byte stain precision");
}
var host = NetworkManager.Singleton;
NetworkManager.Singleton = new NetworkManager(15);
var patient = new TraumaState();
var clientCases = new Cases();
var patientLink = new FieldSession(patient, new Wire(), _ => {},clientCases);
Seed(secondKit); Seed(patientKit);
Hold(local, secondKit);
Hold(other, patientKit);
NetworkManager.Singleton = host;
Tick();
patientLink.Publish(patient.State());
var stainHost=(FieldSession)typeof(Plugin).GetField("field",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(plugin)!;
{
    var retained=Example(7201,"test cargo");
    var gone=Example(7202,"test gone");
    stainHost.Deliver(retained.NetworkObjectId,Supply.Bandage,default);
    stainHost.Deliver(gone.NetworkObjectId,Supply.Bandage,default);
    gone.IsSpawned=false;
    typeof(FieldSession).GetMethod("PurgeMissing",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(stainHost,null);
    Check(stainHost.Held(retained)==Supply.Bandage && stainHost.Held(gone)==Supply.Empty,"LT-03 keep live ship cargo only");
    retained.IsSpawned=false;
    World.items.Remove(7201);
    World.items.Remove(7202);
}
patient.Life.Pressure=.92f;
patientLink.Publish(patient.State());
Check(stainHost.Voice(15)==.65f && stainHost.Stage(15)==StressStage.Panic,"stage change bypasses status heartbeat");
patient.Life.Pressure=0;
patientLink.Publish(patient.State());
Check(stainHost.Voice(15)==0 && stainHost.Stage(15)==StressStage.Calm,"remote recovery");
int heard=Effects.whispers;
patientLink.Breathe(BreathEvent.Pack(Breath.Hold,0,.7f));
Check(Effects.whispers==heard,"silent hold reaches host");
patientLink.Breathe(BreathEvent.Pack(Breath.Inhale,.3f,.9f));
Check(Effects.whispers==heard && host.CustomMessagingManager.LastLength==11,"same-frame release reaches peer in 11 bytes");
patientLink.Breathe(BreathEvent.Pack(Breath.Cough,1,.3f));
Check(Effects.whispers>heard,"cough reaches AI");
heard=Effects.whispers;
patientLink.Breathe(15);
Check(Effects.whispers==heard,"malformed sound ignored by host");
patient.Life.KnockOut(Blackout.Fall, 45, 1, 0);
patientLink.Publish(patient.State());
Check(stainHost.Voice(15)==1 && !spring.Update(other) && spring.Update(local), "remote blackout relayed without hiding host");
patientLink.PublishStains(0xFFEE76312901UL);
Check(stainHost.Stains(15)==0xFFEE76312901UL && patientLink.Stains(15)==stainHost.Stains(15),"compact mask relayed to owner and host");
patientLink.PublishStains(0);
Check(stainHost.Stains(15)!=0,"mask updates throttled");
World.lookingAt = other;
keys[Key.U].isPressed = true;
Tick(2.6f);
Check(!patient.Life.Down && plugin.Body.Kit.Count(Supply.Bandage) == 2, "teammate woken without supplies");
patientLink.PublishStains(0);
Check(stainHost.Stains(15)==0 && patientLink.Stains(15)==0,"clean mask clears all peers");
keys[Key.U].isPressed = false;
Tick();
patient.Hit(Impact.Wound, 20, true, 20, 25, 15);
patientLink.Publish(patient.State());
keys[Key.U].isPressed=true;
Tick(2.2f);
Check(patient.Bleeding>0,"U cannot consume a stored bandage");
keys[Key.U].isPressed=false;
var sharedDressing=Give(local,Supply.Bandage);
patient.Wound=Site.RightForearm;
patientLink.Publish(patient.State());
World.aimedSite=Site.LeftForearm;
local.ActivateItem_performed();
Check(plugin.Body.Treatment==Care.None && sharedDressing.IsSpawned,"wrong arm cannot receive the bandage");
World.aimedSite=Site.RightForearm;
patientLink.Publish(patient.State());
local.ActivateItem_performed();
Tick(2.2f);
Check(patient.Bleeding==0 && !sharedDressing.IsSpawned,"multiplayer physical bandage");
World.aimedSite=Site.None;
patientLink.Publish(patient.State());
Check(Medicine.Dressings(stainHost.Pose(15))==1<<(int)Site.RightForearm,"dressed site replicated to teammate");
Check(Medicine.Splint(Report.BrokenLL|Report.BrokenRA,Site.RightHand)==Care.RightArm,
    "aimed fracture takes priority over default leg");
World.lookingAt=null;
Hold(local,secondKit);
Tick();
local.DamagePlayer(20,fall:true);
Tick();
var stick=Give(other,Supply.Splint);
patientLink.Publish(patient.State());
patientLink.Aid(false,0,Care.Leg,-1);
patientLink.Aid(true,0,Care.Leg,-1);
Check(stick.IsSpawned && plugin.Body.Speed==.4f,"reject immediate physical treatment");
patientLink.Aid(false,0,Care.Leg,-1);
Tick(4);
// The fake client has no Update loop. Keep its report current over the 4s action.
patientLink.Publish(patient.State());
World.near=false;
patientLink.Aid(true,0,Care.Leg,-1);
Check(stick.IsSpawned && plugin.Body.Speed==.4f,"reject out of range");
World.near=true;
patientLink.Aid(false,0,Care.Leg,-1);
Tick(4);
patientLink.Publish(patient.State());
patientLink.Aid(true,0,Care.Leg,-1);
Check(!stick.IsSpawned && plugin.Body.Speed==.7f,"client spends one held splint");
Hold(other,patientKit);
patientLink.EquipHeld();
{
    Hold(local,null); Tick();
    World.lookingAt=other;
    patient.Kit.Select(2);
    patientLink.Publish(patient.State(),open:true);
    Check(stainHost.OfferedSlot(15,plugin.Storage.Get(patientKit))==2,"open kit shares only its selected slot");
    var sameBag=plugin.Storage.Get(patientKit)!;
    stainHost.Take(15,sameBag,0);
    Check(sameBag[0]==Supply.Bandage && World.last==0,"cannot take another slot");
    World.near=false;
    stainHost.Take(15,sameBag,2);
    World.near=true;
    Check(sameBag[2]==Supply.Bandage && World.last==0,"cannot reach a distant teammate bag");
    patientLink.Publish(patient.State());
    stainHost.Take(15,sameBag,2);
    Check(sameBag[2]==Supply.Bandage && World.last==0,"closed kit refuses transfer");
    patientLink.Publish(patient.State(),open:true);
    local.ActivateItem_performed();
    int taken=World.last;
    Check(taken!=0 && patient.Kit[2]==Supply.Empty && sameBag[2]==Supply.Empty,"empty hand takes offered physical item");
    stainHost.Take(15,sameBag,2);
    Check(World.last==taken,"duplicate transfer cannot spawn two items");
    patientLink.Pickup(taken,2);
    patientLink.Publish(patient.State());
    Check(sameBag[2]==Supply.Bandage && World.last==0,"teammate may pack the item again");
    World.lookingAt=null;
    Hold(local,secondKit); Tick();
}
// Free one slot per bag for the handover and transfer tests.
plugin.Storage.Get(patientKit)!.Replace(1,Supply.Splint,Supply.Empty);
patient.Kit.Replace(1,Supply.Splint,Supply.Empty);
plugin.Body.Kit.Replace(0,Supply.Bandage,Supply.Empty);
patientLink.Publish(patient.State());
patientLink.Drop(0, default);
int number = World.last;
Check(number != 0 && patient.Kit[0] == Supply.Empty, "bandage becomes a separate floor item");
local.ActivateItem_performed();
Tick();
Check(plugin.Body.Kit[0] == Supply.Bandage && World.last == 0, "pick up into free medical slot");
patientLink.Pickup(number, 0);
Check(patient.Kit[0] == Supply.Empty, "second pickup of same object rejected");
// The same network object must retain its stock across handoffs, including a late drop request.
Check(patient.Kit.Pounds == 3 && plugin.Body.Kit.Pounds == 6, "each case has its own discounted contents");
var clientStock = patient.Kit.Pack();
Hold(other, null);
Hold(local, patientKit);
Tick();
Check(plugin.Body.Kit.Id == 13 && plugin.Body.Kit.Pack() == clientStock, "new owner sees the same contents");
patientLink.Drop(2, default);
Check(plugin.Body.Kit.Pack() == clientStock && World.last == 0, "former holder cannot remove a bandage");
Hold(other, secondKit);
patientLink.Publish(patient.State());
patientLink.EquipHeld();
Check(patient.Kit.Id == 12 && patient.Kit.Pounds == 6, "second client receives the other physical case");
patientLink.Move(0, 1);
Check(patient.Kit[0] == Supply.Splint && plugin.Storage.Get(secondKit)![0] == Supply.Splint, "client rearrangement reaches the host");
var beforeSwap = patient.Kit.Pack();
patientLink.Move(0,4);
Check(beforeSwap == patient.Kit.Pack(), "host rejects a fifth cell");
patientLink.Move(0,1);
patientLink.Drop(1,default);
int floorSupply = World.last;
Check(floorSupply != 0 && patient.Kit.Pounds == 4, "dropping a splint removes 2 lb");
local.ActivateItem_performed();
Check(!Plugin.GridOpen(local) && plugin.Body.Kit[0] == Supply.Splint && World.last == 0, "point and click to pack a medical item");
Check(plugin.Body.Kit.Pounds == 5 && clientCases.Get(patientKit)!.Pounds == 5, "compressed weight synchronized after transfer");
patientLink.Pickup(floorSupply,1);
Check(patient.Kit[1] == Supply.Empty, "same floor supply cannot be collected twice");

Hold(local, null);
Tick();
Check(!plugin.Body.Kit.Available && plugin.Body.Kit.Count(Supply.Empty)==4, "dropping case removes access immediately");
var obj = Example(31, "Battery");
Hold(local,obj);
Tick();
local.ActivateItem_performed();
obj.UseItemOnClient();
Check(local.uses==1 && obj.uses==1 && !Plugin.GridOpen(local), "normal equipment use passes through");
Check(!plugin.Storage.IsCase(Example(32,"Medkit poster")) && !plugin.Storage.IsCase(Example(33,"Medkit scrap")), "no partial medkit name matches");
var defined = new Cases("Travel clinic;id812");
var special = Example(34, "Somethíng");
special.itemProperties.itemId = 812;
Check(defined.Native(Example(35,"Travel clinic")) && defined.Native(special), "custom exact names and ids");
Hold(local,patientKit);
Tick();
var hud = new HUDManager();
local.carryWeight = 1.21f;
local.ItemSlots[1] = patientKit;
local.ItemOnlySlot = patientKit;
float effective = 1.21f + 5f/105f;
for (int i=0; i<10; i++) { local.Update(); hud.UpdateWeightCounter(); }
Check(MathF.Abs(hud.load-effective)<.00001f && local.totalWeight==hud.load, "counter and movement count one payload only once");
Check(local.carryWeight == 1.21f, "base weight never accumulates a delta");
Hold(local,null);
Tick();
local.Update();
Check(local.totalWeight==effective && !plugin.Body.Kit.Available, "pocketed case still weighs the same without access");
local.ItemOnlySlot = null;
local.ItemSlots[1] = null;
Tick();
local.Update();
Check(local.totalWeight==1.21f, "case removed from inventory clears the payload");
Hold(local,patientKit);
Tick();
int hpBefore = local.health;
local.ActivateItem_performed();
Tick();
Check(Plugin.GridOpen(local) && local.uses==1 && Cursor.visible, "use opens the physical medkit instead of healing");
// The blink overlay also draws textures. Compare both grids on an open-eye frame.
if(plugin.Body.Life.EyesClosed) Tick(Vitals.BlinkSeconds+.01f);
GUI.boxes=0;
Call("OnGUI");
Check(GUI.boxes>25,"open medic bag actually paints during repaint");
Visor.simulateNative=true;
Call("RenderFrame");
GUI.boxes=0;
Call("OnGUI");
Check(Visor.MenuVisible && GUI.boxes==0,"native bag suppresses second grid");
Visor.simulateNative=false;
Call("RenderFrame");
Call("OnGUI");
Check(!Visor.MenuVisible && GUI.boxes>25,"missing native HUD falls back to overlay");
patientKit.UseItemOnClient();
local.ActivateItem_canceled();
local.OpenMenu_performed();
Check(!local.inSpecialMenu && local.uses==1, "escape and activation release cannot trigger normal actions with open case");
Check(patientKit.uses==0 && local.health==hpBefore, "secondary use path suppressed");
var mouse = Mouse.current;
void PointAt(int index)
{
    mouse.position.value = new Vector2 {
        x = CaseMenu.OriginX + (CaseMenu.Left(index)+70)*CaseMenu.Scale,
        y = Screen.height - CaseMenu.OriginY - (CaseMenu.Top(index)+60)*CaseMenu.Scale
    };
}
void DragTo(int from,int to)
{
    PointAt(from);
    mouse.leftButton.wasPressedThisFrame = mouse.leftButton.isPressed = true;
    Tick();
    mouse.leftButton.wasPressedThisFrame = mouse.leftButton.isPressed = false;
    PointAt(to);
    mouse.leftButton.wasReleasedThisFrame = true;
    Tick();
    mouse.leftButton.wasReleasedThisFrame = false;
}
var clickTest=new CaseMenu();
clickTest.Show(plugin.Body.Kit);
PointAt(0);
mouse.leftButton.wasPressedThisFrame=mouse.leftButton.isPressed=true;
clickTest.Poll(plugin.Body.Kit,out _,out _);
Check(clickTest.Drag==0,"first press after opening with released mouse starts drag");
mouse.leftButton.wasPressedThisFrame=mouse.leftButton.isPressed=false;
clickTest.Poll(plugin.Body.Kit,out _,out _);
mouse.position.value=new Vector2 {x=CaseMenu.OriginX+390*CaseMenu.Scale,y=Screen.height-CaseMenu.OriginY-28*CaseMenu.Scale};
mouse.leftButton.wasPressedThisFrame=true;
clickTest.Poll(plugin.Body.Kit,out _,out _);
Check(!clickTest.Open && Cursor.visible,"X closes panel and restores prior cursor");
mouse.leftButton.wasPressedThisFrame=false;
DragTo(0,1);
Check(plugin.Body.Kit[0]==Supply.Empty && plugin.Body.Kit[1]==Supply.Splint, "drag into an empty slot");
DragTo(1,2);
Check(plugin.Body.Kit[1]==Supply.Bandage && plugin.Body.Kit[2]==Supply.Splint, "drag swaps occupied cells");
PointAt(1);
mouse.rightButton.wasPressedThisFrame=true;
Tick();
mouse.rightButton.wasPressedThisFrame=false;
Check(plugin.Body.Kit[1]==Supply.Empty && World.last!=0 && plugin.Body.Kit.Pounds==4, "right click places one medical item on the floor");
keys[Key.M].wasPressedThisFrame=true;
Tick();
keys[Key.M].wasPressedThisFrame=false;
local.ActivateItem_performed();
Tick();
Check(plugin.Body.Kit[1]==Supply.Bandage && World.last==0, "pick up into a selected grid cell");
Hold(local,null);
Tick();
Check(!Plugin.GridOpen(local) && !Cursor.visible && Cursor.lockState==CursorLockMode.Locked, "losing case restores mouse capture");
local.disableLookInput=true;
Cursor.visible=true;
Cursor.lockState=CursorLockMode.None;
local.quickMenuManager.isMenuOpen=true;
Tick();
Check(Cursor.visible && local.disableLookInput,"pause owns cursor");
local.quickMenuManager.isMenuOpen=false;
local.isTypingChat=true;
Tick();
Check(Cursor.visible && local.disableLookInput,"chat owns cursor");
local.isTypingChat=false;
local.inTerminalMenu=true;
Tick();
Check(Cursor.visible && local.disableLookInput,"terminal owns cursor");
local.inTerminalMenu=false;
Tick();
Check(!local.disableLookInput && !Cursor.visible && Cursor.lockState==CursorLockMode.Locked,"recover stale look lock and cursor");
var belt = new BeltBagItem { IsSpawned=true, NetworkObjectId=99 };
World.items[99] = belt;
Hold(local,belt);
Tick();
belt.TryAddObjectToBag(obj);
Check(belt.objectsInBag.Count==1 && !plugin.Body.Kit.Available, "regular belt bag accepts regular items");
keys[Key.M].wasPressedThisFrame=true;
Tick();
keys[Key.M].wasPressedThisFrame=false;
Check(!plugin.Body.Kit.Available && belt.objectsInBag.Count==1, "full belt bag never converted");
belt.objectsInBag.Clear();
keys[Key.M].wasPressedThisFrame=true;
Tick();
keys[Key.M].wasPressedThisFrame=false;
Check(Plugin.GridOpen(local) && plugin.Body.Kit.Id==99 && clientCases.Get(belt)!=null, "empty belt bag converted only on request");
Check(plugin.Body.Kit.Pounds==0,"conversion gives no free medication");
Seed(belt);
belt.TryAddObjectToBag(obj);
Check(belt.objectsInBag.Count==0, "medical case rejects ordinary loot");
keys[Key.M].wasPressedThisFrame=true;
Tick();
keys[Key.M].wasPressedThisFrame=false;
Check(!Plugin.GridOpen(local), "M closes case");
belt.ItemActivate(true);
belt.TryCheckBagContents();
belt.ItemInteractLeftRight(false);
Check(belt.uses==0,"converted bag cannot reopen vanilla storage");
keys[Key.X].wasPressedThisFrame=true;
Tick();
keys[Key.X].wasPressedThisFrame=false;
int dropped = World.last;
Check(dropped!=0 && plugin.Body.Kit.Count(Supply.Empty)==1, "converted bag drops one item");
local.ActivateItem_performed();
Tick();
Check(Plugin.GridOpen(local) && World.last==dropped, "primary inspects converted bag even over a supply");
belt.ItemInteractLeftRightOnClient(false);
Check(World.last==dropped, "open bag ignores secondary use");
keys[Key.M].wasPressedThisFrame=true;
Tick();
keys[Key.M].wasPressedThisFrame=false;
belt.ItemInteractLeftRightOnClient(true);
Check(World.last==dropped && belt.uses==0, "tertiary interaction cannot collect items");
World.onTarget = false;
belt.ItemInteractLeftRightOnClient(false);
Check(World.last==dropped, "secondary needs a medical item under the crosshair");
World.onTarget = true;
local.isTypingChat = true;
belt.ItemInteractLeftRightOnClient(false);
local.isTypingChat = false;
Check(World.last==dropped, "chat blocks secondary pickup");
belt.ItemInteractLeftRightOnClient(false);
Check(World.last==0 && plugin.Body.Kit.Pounds==6 && belt.objectsInBag.Count==0 && belt.uses==0,
    "secondary packs aimed supply only into medical storage");
Check(clientCases.Get(belt)!.Pack()==plugin.Body.Kit.Pack(), "secondary pickup synchronizes the case");
var regular = new BeltBagItem { IsSpawned=true, NetworkObjectId=302 };
regular.ItemInteractLeftRightOnClient(false);
Check(regular.uses==1, "ordinary bag keeps standard secondary use");
regular.TryAddObjectToBag(belt);
Check(regular.objectsInBag.Count==0,"cannot bypass weight by nesting a loaded case");
regular.TryAddObjectToBag(obj);
Check(regular.objectsInBag.Count==1,"ordinary belt bags are still independent");
clientCases.Clear();
patient.Equip(null);
Time.time += 1.1f;
patientLink.Publish(patient.State());
patientLink.EquipHeld();
Check(patient.Kit.Id == 12 && patient.Kit.Pounds == 4, "heartbeat restores late snapshot without restocking");
Hold(local,null);
Tick();

{
    plugin.Body.Reset();
    patient.Reset();
    var oldPart=TraumaWorld.last;
    patient.Sever(Limb.RightArm);
    patientLink.Publish(patient.State());
    Check(TraumaWorld.last==oldPart && stainHost.Missing(15)==0,"LT-S01 unconfirmed telemetry cannot create a limb");
    stainHost.DamageEvent(15);
    Time.time+=1.1f;
    patientLink.Publish(patient.State());
    World.lookingAt=other;
    World.aimedSite=Site.RightForearm;
    var hydraulic=Give(local,Supply.Bionic);
    local.ActivateItem_performed();Tick();
    Check(hydraulic.IsSpawned && plugin.Body.Treatment==Care.None,"open stump rejects attachment");
    patient.ApplyCare(Care.Bandage);
    patientLink.Publish(patient.State());Tick();
    local.ActivateItem_performed();Tick();
    Check(hydraulic.IsSpawned && plugin.Body.Treatment==Care.None,"partial dressing still bleeds");
    patient.ApplyCare(Care.Bandage);
    patientLink.Publish(patient.State());Tick();
    World.aimedSite=Site.LeftShoulder;
    local.ActivateItem_performed();Tick();
    Check(hydraulic.IsSpawned && plugin.Body.Treatment==Care.None,"healthy side rejected");
    World.aimedSite=Site.RightShoulder;
    local.ActivateItem_performed();Tick(.3f);
    World.injectionNear=false;Tick();World.injectionNear=true;
    Check(hydraulic.IsSpawned && plugin.Body.Treatment==Care.None,"prosthesis out of range cancels");
    local.ActivateItem_performed();Tick(.4f);
    World.aimedSite=Site.Chest;Tick();
    Check(hydraulic.IsSpawned && plugin.Body.Treatment==Care.None,"lost stump cancels");
    World.aimedSite=Site.RightShoulder;
    patientLink.Publish(patient.State());Tick();
    local.ActivateItem_performed();
    Tick(2);patientLink.Publish(patient.State());Tick(2.2f);
    Check(!hydraulic.IsSpawned && patient.Fitted(Limb.RightArm)==Prosthesis.Bionic &&
        plugin.Body.Prosthetics==0,"remote installation only affects patient");
    patientLink.Publish(patient.State());Tick();
    Check(Medicine.Readout(Supply.Scanner,patient.Monitor,patient.State(),default,patient.SocketStatus).Contains("RA BIONIC"),"scanner distinguishes bionic arm");
    World.lookingAt=null;
    plugin.Body.Sever(Limb.LeftLeg);
    plugin.Body.ApplyCare(Care.Pressure);
    plugin.Body.Sever(Limb.RightArm);
    Tick();
    World.aimedSite=Site.LeftThigh;
    var mechanical=Give(local,Supply.Prosthetic);
    local.ActivateItem_performed();
    Tick(plugin.Body.Duration+.2f);
    Check(!mechanical.IsSpawned && plugin.Body.Fitted(Limb.LeftLeg)==Prosthesis.Basic && plugin.Body.Bleeding>0,"separate stump status and self attachment");
    World.aimedSite=Site.None;
    plugin.Body.Reset();patient.Reset();patientLink.Publish(patient.State());Tick();
}
// Two real FieldSessions sharing a host and two different physical bags.
{
    plugin.Body.Reset();
    patient.Reset();
    patient.Hit(Impact.Fall,25,true,20,20,15);
    patient.Hit(Impact.Fall,25,false,20,20,15);
    patientLink.Publish(patient.State());
    World.lookingAt=other;
    keys[Key.R].isPressed=true;
    Tick();
    Check(plugin.Body.Display(Limb.RightLeg)==Condition.Broken,"read-only inspection");
    patient.Detail(Site.LeftShin,Lesion.Fracture);
    patient.Injure(Report.Ribs);
    patientLink.Publish(patient.State());Tick();
    Check(plugin.Body.ExamDetails[Site.LeftShin]==Lesion.Fracture && plugin.Body.ExamDetails[Site.Chest]==Lesion.Fracture,"remote chart survives v10 wire");
    patient.Detail(Site.LeftShin,Lesion.Shattered);patientLink.Publish(patient.State());Tick();
    Check(plugin.Body.ExamDetails[Site.LeftShin]==Lesion.Shattered,"detail refresh without report change");
    var pen38=Give(local,Supply.Epinephrine);
    World.aimedSite=Site.Head;local.ActivateItem_performed();Tick();
    Check(plugin.Body.Treatment==Care.None && pen38.IsSpawned,"head excluded from injection");
    World.aimedSite=Site.Chest;local.ActivateItem_performed();Tick(.35f);
    World.injectionNear=false;Tick();World.injectionNear=true;
    Check(plugin.Body.Treatment==Care.None && pen38.IsSpawned,"stepping out of injection range cancels");
    World.aimedSite=Site.RightForearm;patientLink.Publish(patient.State());local.ActivateItem_performed();Tick(1.3f);
    Check(patient.Life.Stimulated && !pen38.IsSpawned && !plugin.Body.Life.Stimulated,"remote arm injection applies only to patient");
    World.aimedSite=Site.None;patient.Life.Reset();patientLink.Publish(patient.State());Tick();
    var stock=Give(local,Supply.Splint);
    local.ActivateItem_performed();
    Tick(.5f);
    World.lookingAt=null;Tick();
    Check(stock.IsSpawned && plugin.Body.Treatment==Care.None,"lost aim cancels held aid");
    World.lookingAt=other;
    var competing=Give(other,Supply.Splint);
    patientLink.Publish(patient.State());
    patientLink.Aid(false,15,Care.LeftLeg,-1);
    local.ActivateItem_performed();
    Tick(2);patientLink.Publish(patient.State());Tick(2.2f);
    patientLink.Aid(true,15,Care.LeftLeg,-1);
    Check(patient[Limb.LeftLeg]==Condition.Splinted && patient[Limb.RightLeg]==Condition.Broken,"competing aid does not spill to opposite leg");
    Check(competing.IsSpawned && !stock.IsSpawned,"only first helper spends a splint");
    other.isUnderwater=true;
    round.drowningTimer=.3f;
    patient.Life.SyncWater(.3f);
    patientLink.Publish(patient.State());
    var oxygen=Give(local,Supply.Oxygen);
    local.ActivateItem_performed();
    Tick(2);patientLink.Publish(patient.State());Tick(2.2f);
    Check(oxygen.IsSpawned && patient.Life.Air<.4f && patientLink.SupplyPressure(15)<0,"mask alone supplies no gas");
var savedSlots=(GrabbableObject?[])local.ItemSlots.Clone();
var savedPatientSlot=other.ItemSlots[0];
var cylinder=Give(local,Supply.Tank);
var gasId=cylinder.NetworkObjectId;
local.ItemSlots[0]=cylinder;
other.ItemSlots[0]=oxygen;
World.near=false;
local.ActivateItem_performed();
Check(patientLink.SupplyPressure(15)<0,"hose refuses distant connection");
World.near=true;
local.ActivateItem_performed();
Tick(.6f);
patientLink.TickGas(.6f);
Check(patient.Life.Sealed && patientLink.Pressure(gasId) is >.98f and <1,"hose relays pressure from host");
patient.Life.Irritant=true;
patient.Life.Tick(2,false,false,true,true,20,0,0);
Check(patient.Life.Air<.99f,"sealed mask still requires manual breathing");
patient.Life.Tick(1.6f,true,false,true,true,20,0,0,true);
Check(patient.Life.Air>.99f && patient.Life.SpO2>.98f && !patient.Life.EyesClosed,"sealed mask supplies oxygen underwater and excludes steam");
patient.Life.Irritant=false;
World.near=false;
Tick();
patientLink.TickGas(.02f);
Check(!patient.Life.Sealed && patientLink.SupplyPressure(15)<0,"hose breaks out of reach");
World.near=true;
other.ItemSlots[0]=savedPatientSlot;
World.lookingAt=null;
local.ItemSlots[1]=oxygen;
local.isUnderwater=true;
local.ActivateItem_performed();
Tick(.2f);
Check(plugin.Body.Life.Sealed && round.drowningTimer==1,"local sealed circuit prevents drowning");
local.ItemSlots[0]=null;
Tick();
float residual=stainHost.Pressure(gasId);
Tick(.12f);
Check(!plugin.Body.Life.Sealed && residual<1 && stainHost.Pressure(gasId)==residual,"dropped cylinder retains remaining gas");
local.ItemSlots[0]=cylinder;
stainHost.SetPressure(gasId,10);
local.ActivateItem_performed();
Tick(.2f);
Check(stainHost.Pressure(gasId)==0 && patientLink.Pressure(gasId)==0 && !plugin.Body.Life.Sealed,"empty tank cuts off both peers");
local.isUnderwater=false;
local.ItemSlots=savedSlots;
World.lookingAt=other;
Check(StockCode.Valid(-10001) && StockCode.Valid(-1) && !StockCode.Valid(-10002),"cargo bounds for physical tanks");
var goggles=new Vitals();
goggles.Tick(.4f,false,false,false,true,20,0,0);
goggles.Irritant=true;
goggles.Tick(.4f,false,false,false,true,20,0,0);
Check(!goggles.EyesClosed && goggles.Lid==0,"steam and water stay outside the visor");
goggles.HeadImpact(35,false,false,false);
goggles.HeadImpact(19,false,false,true);
goggles.HeadImpact(24,false,true,false);
goggles.Tick(.2f,false,false,false,false,20,0,0);
Check(goggles.Diplopia==0 && goggles.Scuffs==0,"no ghost for non-head hits or light trauma");
foreach(var hit in new[]{(25,false,false,true),(25,false,true,false),(10,true,false,false)})
{
    goggles.HeadImpact(hit.Item1,hit.Item2,hit.Item3,hit.Item4);
    goggles.Tick(.2f,false,false,false,false,20,0,0);
    Check(goggles.Diplopia==1,"impact starts a short ghost");
    goggles.Tick(3,false,false,false,false,20,0,0);
    Check(goggles.Diplopia is >0 and <1,"ghost fades");
    goggles.Tick(.81f,false,false,false,false,20,0,0);
    Check(goggles.Diplopia==0,"ghost expires");
}
goggles.WipeGlass();
Check(goggles.Scuffs>0,"cracks remain after wipe");
goggles.Reset();
goggles.Flash();
goggles.Tick(.02f,false,false,false,false,20,0,0);
Check(goggles.EyesClosed,"flash reflex");
goggles.Tick(7,false,false,false,false,20,0,0);
Check(!goggles.EyesClosed,"no periodic blink after flash");
goggles.Debt=.95f;
goggles.Tick(.02f,false,false,false,false,20,0,0);
Check(goggles.EyesClosed,"fatigue blink");
goggles.Reset();
goggles.Circulation(.48f,0,false);
goggles.Tick(.02f,false,false,false,false,20,0,0);
Check(goggles.EyesClosed,"blood loss blink");
var lampEyes=new EyeAdaptation();
for(int i=0;i<90;i++) lampEyes.Update(.1f,.01f,true);
float darkEV=lampEyes.EV;
bool smoothLamp=true;
for(int i=0;i<20;i++)
{
    float beforeLamp=lampEyes.EV;
    lampEyes.Update(.1f,.01f,true,1,true);
    smoothLamp&=Math.Abs(lampEyes.EV-beforeLamp)<=.1601f;
}
Check(smoothLamp && darkEV>.88f && darkEV<=.9f && lampEyes.EV<.05f,"torch contracts adapted eyes within exposure rate limits");
    other.isUnderwater=false;
    patientLink.Publish(patient.State());
    var relief=Give(local,Supply.Relief);
    local.ActivateItem_performed();
    Tick(2);patientLink.Publish(patient.State());Tick(2.2f);
    Check(!relief.IsSpawned && patient.ReliefSeconds==45,"physical relief dose");
    var probe=Give(local,Supply.Monitor);
    local.ActivateItem_performed();
    Check(probe.IsSpawned && plugin.Body.Treatment==Care.None && plugin.Measurement.Contains("BPM") &&
        !plugin.Measurement.Contains("BLOOD"),"pulse oximeter screen has a reusable basic reading");
    var scanner=Give(local,Supply.Scanner);
    local.ActivateItem_performed();
    Check(scanner.IsSpawned && plugin.Measurement.Contains("BLOOD") && plugin.Measurement.Contains("RL FX"),
        "scanner displays patient readings and fracture side");
    Check(Medicine.Readout(Supply.Scanner,0,Report.None,default)=="NO SIGNAL","unavailable reading is not shown as healthy");
    keys[Key.R].isPressed=false;World.lookingAt=null;
    Hold(local,null);Hold(other,null);Tick();
    var single=new TraumaState();
    single.Sever(Limb.LeftArm);
    Check(!single.Advance(Care.Bandage,2) && single.Advance(Care.Bandage,1),"one-handed dressing takes three seconds");
    single.Sever(Limb.RightArm);
    Check(!single.Advance(Care.Bandage,10) && single.Advance(Care.Ship,6),"no hands requires help or ship");
}

Check(plugin.Storage.Native(Example(607,"Medic Bag")), "Medic Bag from BepInEx log is recognized by display name");
{
    var t=new TraumaState();
    Check(Medicine.Unpack(0)==0 && Medicine.Unpack(.125f)==.5f && Medicine.Unpack(.25f)==1 &&
        Medicine.Unpack(1)==1,"seal peels off in first quarter of procedure");
    t.Advance(Care.Oxygen,.3f);
    Check(Medicine.Self(Medicine.Pose(t)) && Medicine.Gesture(Medicine.Pose(t))==Care.Oxygen,
        "self treatment gesture replicates");
    t.Advance(Care.Oxygen,.3f,true);
    Check(!Medicine.Self(Medicine.Pose(t)),"teammate treatment reaches forward");
    t.Cancel();
    Check(Medicine.Gesture(Medicine.Pose(t))==Care.None,"cancel resets treatment animation");
    Check(!TraumaState.Indicated(Care.Transfusion,t.State(),t.Monitor),"no transfusion with full blood");
    t.Hit(Impact.Wound,45,true,20,25,15);
    t.Circulate(50,false);
    float start=t.Blood;
    t.ApplyCare(Care.Transfusion);
    Check(Math.Abs(t.Blood-start-.35f)<.001f && t.Bleeding==2,"transfusion restores blood without stopping a wound");
    t.Wound=Site.LeftThigh;
    t.ApplyCare(Care.Pressure);
    Check(Medicine.Pressure(Medicine.Pose(t))==1 && Medicine.Wound(Medicine.Pose(t))==Site.None,
        "pressure wrap persists on the treated thigh");
    t.ApplyCare(Care.Ship);
    Check(Medicine.Dressings(Medicine.Pose(t))==0 && t.Compression==0,"ship removes medical wraps");
    t.ApplyCare(Care.Transfusion);
    Check(t.Blood==1 && t.Bleeding==0,"pressure dressing stops heavy bleeding and transfusion clamps");
    t.ApplyCare(Care.Tank);
    Check(!t.UseReserve() && !TraumaState.Indicated(Care.Tank,t.State(),t.Monitor),"reserve waits and cannot stack");
    t.Life.SyncWater(.15f);
    Check(t.UseReserve() && t.Life.Air==1 && !t.Reserve && !t.UseReserve(),"tank delivers a single emergency refill");
}
var wounded = new TraumaState();
Check(wounded.Sever(Limb.LeftLeg) && wounded.Crawling && !wounded.CanRun && wounded.Speed == .18f, "loss of one leg leaves crawl only");
Check(!wounded.Sever(Limb.LeftLeg) && wounded.LostLegs == 1, "same leg cannot be lost twice");
wounded.ApplyCare(Care.Leg);
wounded.ApplyCare(Care.Ship);
Check(wounded.Crawling && wounded.Bleeding == 0 && wounded.NextCare(true) == Care.None, "treatment stops bleeding without regrowing limbs");
wounded.Sever(Limb.RightLeg);
Check(wounded.Speed == .11f && wounded.PickLoss(true,true)==Limb.LeftArm, "second leg slows crawl and subsequent losses target intact limbs");
wounded.Sever(Limb.RightArm);
Check(wounded.Capacity == 2 && wounded.Utility && !wounded.CanHold(true) && wounded.Slots(4) == 2, "one hand retains two slots and utility");
wounded.Sever(Limb.LeftArm);
Check(wounded.Speed>0 && wounded.Speed<.04f,"slow spinal movement without limbs");
Check(!wounded.Utility && !wounded.CanHold(false) && wounded.Slots(4) == 0 && wounded.PickLoss(true,false)==null, "both hand losses remove utility and all regular slots");
Check((wounded.State() & Report.Loss)==Report.Loss && (wounded.State() & (Report.Leg | Report.Arm)) == 0, "missing limbs use independent network flags and never request splints");
wounded.Reset();
Check(!wounded.Crawling && wounded.Utility && wounded.Slots(4)==4 && wounded.CanRun, "new round restores all limbs");
Check(BoneNames.Match("arm.L_upper",Limb.LeftArm) && BoneNames.Match("thigh.R",Limb.RightLeg) &&
    BoneNames.Match("spine.004",Limb.Head) && !BoneNames.Match("arm.R_lower",Limb.LeftArm), "generic rig bone variants and side selection");
Check(BoneNames.Match("mixamorig:LeftUpLeg",Limb.LeftLeg) && BoneNames.Match("RightUpperArm",Limb.RightArm), "humanoid bone aliases");

plugin.Body.Reset();
local.health=100;
other.health=100;
Hold(other,null);
patient.Reset();
World.lookingAt = other;
patientLink.Publish(patient.State());
void CarryKey()
{
    keys[Key.Y].wasPressedThisFrame=true;
    Tick();
    keys[Key.Y].wasPressedThisFrame=false;
    Tick();
}
CarryKey();
Check(!plugin.Body.Carrying && !patient.Carried,"healthy teammate cannot be picked up");
patient.Life.KnockOut(Blackout.Air,0,0,0);
patientLink.Publish(patient.State());
CarryKey();
Check(plugin.Body.Carrying && patient.Carried,"carry unconscious teammate without missing limbs");
CarryKey();
Check(!plugin.Body.Carrying && !patient.Carried && patient.Life.Down,"lower unconscious teammate without waking");
{
    var case36=new TraumaState();
    case36.Sever(Limb.LeftArm);
    case36.Life.SyncWater(.3f);
    case36.ClinicalStep(1,false);
    Check(case36.Bleeding==0 && case36.LostArms==1 && case36.Life.SpO2>.3f,"clinical stabilization precedes limb repair");
    case36.ClinicalStep(19,true);
    Check(case36.LostArms==0 && case36.Life.Missing==0 && case36.Life.SpO2==1,"clinical completion restores limb and oxygen");
    case36.OnCot=true;
    Check(case36.Immobile && case36.Speed==0,"bed locks movement");
    case36.Reset();
    Check(!case36.OnCot && !case36.Immobile,"bed clears on reset");
    Check(Examination.Zone(Site.Chest)==CheckZone.Chest && Examination.Zone(Site.Ear)==CheckZone.Mask &&
        Examination.Zone(Site.Abdomen)==CheckZone.Touch,"three examination zones");
    Anatomy sites36=default;
    sites36[Site.RightHand]=Lesion.Dislocation;
    Check(Examination.Pain(Site.RightHand,sites36,0) && !Examination.Pain(Site.LeftHand,sites36,0),"pain follows injured side");
    Check(Examination.Wet(Site.LeftShin,Site.LeftFoot,Report.Blood) &&
        !Examination.Wet(Site.RightShin,Site.LeftFoot,Report.Blood) &&
        !Examination.Wet(Site.LeftShin,Site.LeftFoot,0),"glove contact requires a bleeding site");
    Check(Examination.Strength(0)==0 && Examination.Strength(40<<8)<Examination.Strength(100<<8),"blood loss weakens audible pulse");
}
var folded=Give(local,Supply.Stretcher);
local.ActivateItem_performed();
Check(plugin.Body.Carrying && patient.Transport==Rescue.Litter && plugin.Body.Speed==.43f && folded.IsSpawned,"carried stretcher deploys for a single rescuer");
int tacticalBefore=local.interacts;
local.hoveringOverTrigger=new InteractTrigger {isLadder=true,specialCharacterAnimation=true};
local.Interact_performed();
local.hoveringOverTrigger=null;
local.isClimbingLadder=true;
Tick(.25f);
Check(local.interacts==tacticalBefore+1 && patient.Carried,"tactical litter remains secured on ladder");
local.isClimbingLadder=false;
local.inVehicleAnimation=true;
Tick(.25f);
Check(patient.Carried,"boarding vehicle retains tactical patient");
local.inVehicleAnimation=false;
Hold(local,null);
Tick(.3f);
Check(!plugin.Body.Carrying && !patient.Carried && folded.IsSpawned,"losing the stretcher releases the patient");
CarryKey();
patient.Life.Wake();
patient.Life.Tick(3.1f,false,false,false,false,20,0,0);
patientLink.Publish(patient.State());
Time.time+=.3f;
Tick();
Check(!plugin.Body.Carrying && !patient.Carried,"uninjured passenger released on waking");
int beforeSpawn=TraumaWorld.last;
World.players.Remove(15);
stainHost.DamageEvent(15);
patient.Sever(Limb.RightLeg);
patientLink.Publish(patient.State());
Check(TraumaWorld.last==beforeSpawn,"defer spawn while player object is missing");
World.players[15]=other;
Time.time+=1.2f;
patientLink.Publish(patient.State());
Check(TraumaWorld.last>beforeSpawn,"recover missed limb spawn on next status");
int limbNumber = TraumaWorld.last;
Check(limbNumber>0 && patientLink.Missing(15)==Report.LostRightLeg,"host spawns one part on limb loss");
Time.time+=1.2f;
patientLink.Publish(patient.State());
Check(limbNumber==TraumaWorld.last,"heartbeat cannot duplicate parts");
World.near=false;
CarryKey();
Check(!plugin.Body.Carrying && !patient.Carried,"out of range lift denied");
World.near=true;
CarryKey();
Check(plugin.Body.Carrying && patient.Carried && patientLink.Passenger(15,out ulong rescuer) && rescuer==0, "host carries client");
int previousLook = local.looks;
local.PlayerLookInput();
Check(local.looks == previousLook+1,"carrier can still turn and navigate");
Check(!plugin.Body.CanRun && plugin.Body.Speed==.58f && patient.Speed==0 && !patient.CanRun, "passenger immobilized and carrier slowed");
Check(local.FirstEmptyItemSlot()==-1 && !patient.CanPickUp(0,false), "carrying keeps hands busy on both ends");
patientLink.Lift(Cases.NoId,limbNumber);
Check(patient.Carried && !patient.HoldingPart,"no chained carries");
patientLink.PutDown();
Check(!plugin.Body.Carrying && !patient.Carried && patient.Speed==.18f,"passenger can leave and resume crawling");
{
    Check(FieldSession.Select(Report.Leg,false)==Rescue.Support &&
        FieldSession.Select(Report.LostLegs,false)==Rescue.Drag,"choose support or drag from condition");
    local.isCrouching=true;
    CarryKey();
    Check(patient.Transport==Rescue.Drag && plugin.Body.Speed==.39f,"crouching rescuer drags patient");
    local.isCrouching=false;
    local.fallValue=-12;
    Tick(.3f);
    local.fallValue=0;
    Check(!patient.Carried && !plugin.Body.Occupied,"fall releases both players");
    CarryKey();
    Check(patient.Transport==Rescue.Support,"one leg permits shoulder support");
    patientLink.PublishStains(0xAB1122334455UL);
    var helperPlayer=new PlayerControllerB{actualClientId=20};
    World.players[20]=helperPlayer;
    NetworkManager.Singleton=new NetworkManager(20);
    var helperBody=new TraumaState();
    var helperLink=new FieldSession(helperBody,new Wire(),_=>{},new Cases());
    NetworkManager.Singleton=host;
    helperLink.Publish(helperBody.State());
    Check(helperLink.Stains(15)==0xAB1122334455UL,"late join receives active stain mask");
    Check(helperLink.Passenger(15,out var lead) && lead==0,"joining player receives current rescue");
    var kept=Example(7201,"Air horn");
    other.ItemSlots[0]=kept;
    helperLink.Lift(15);
    Check(helperBody.Carrying && patient.Carried && plugin.Body.Carrying &&
        patient.Transport==Rescue.Stretcher && helperLink.Partner(0)==20,"second carrier deploys stretcher");
    Check(helperBody.Speed==.78f && plugin.Body.Speed==.78f && !helperBody.CanRun,"shared walking pace");
    helperLink.PutDown();
    Check(!helperBody.Occupied && !patient.Carried && !plugin.Body.Carrying,"helper releases group");
    var twin=Give(local,Supply.Stretcher);
    local.ActivateItem_performed();
    helperLink.Lift(15);
    Check(helperBody.Speed==.93f && plugin.Body.Speed==.93f && patient.Transport==Rescue.Stretcher,
        "deployed tactical handles allow near walking pace");
    World.players.Remove(20);
    Tick(.3f);
    Check(!helperBody.Carrying && patient.Carried && patient.Transport==Rescue.Litter && plugin.Body.Speed==.43f,
        "tactical litter remains strapped when helper disconnects");
    CarryKey();
    Hold(local,null);
    World.players[20]=helperPlayer;
    helperLink.Publish(helperBody.State());
    CarryKey();helperLink.Lift(15);
    World.players.Remove(20);
    Tick(.3f);
    Check(!patient.Carried && !plugin.Body.Carrying && !helperBody.Carrying,"helper disconnect releases stretcher");
    Check(other.ItemSlots[0]==kept && kept.IsSpawned,"patient inventory survives carrier disconnect");
    other.ItemSlots[0]=null;
    helperLink.Close();
    NetworkManager.clients.Remove(20);
    CarryKey();
    round.shipHasLanded=false;
    Tick();
    Check(!patient.Carried && !plugin.Body.Carrying,"flight transition releases patient");
    round.shipHasLanded=true;
    Tick();
    patientLink.Publish(patient.State());
    CarryKey();
    Check(patient.Carried,"fresh lift after landing");
    Time.time+=3.8f;
    Tick();
    Check(!plugin.Body.Carrying && !patient.Carried,"stale participant timeout");
    patientLink.Publish(patient.State());
    CarryKey();
    Check(plugin.Body.Carrying,"reconnected patient can receive support");
    round.shipIsLeaving=true;
    Tick();
    Check(!patient.Carried && !plugin.Body.Carrying,"takeoff frees passenger and carrier");
    round.shipIsLeaving=false;
    Tick();
    patientLink.Publish(patient.State());
}
TraumaWorld.aimed=limbNumber;
CarryKey();
Check(plugin.Body.HoldingPart && TraumaWorld.holder==0,"part in host hands");
patientLink.Lift(Cases.NoId,limbNumber);
Check(!patient.HoldingPart && TraumaWorld.holder==0,"other player cannot take the same part");
CarryKey();
Check(!plugin.Body.HoldingPart && TraumaWorld.holder==Cases.NoId, "part released on ground");
patientLink.Lift(Cases.NoId,limbNumber);
Check(patient.HoldingPart && TraumaWorld.holder==15, "other player can pick up released part");
patientLink.PutDown();
TraumaWorld.aimed=0;
CarryKey();
TraumaWorld.together=false;
Tick(.4f);
Check(!plugin.Body.Carrying && !patient.Carried,"separation releases passenger");
TraumaWorld.together=true;
World.lookingAt=null;
patient.Reset();
patientLink.Publish(patient.State());
plugin.Body.Sever(Limb.LeftArm);
Tick();
patientLink.Lift(0);
Check(patient.Carrying && plugin.Body.Carried,"client can carry host");
patientLink.PutDown();
plugin.Body.Reset();
Tick();

{
    var model=plugin.Body;
    Check(!model.Fit(Limb.LeftArm,Prosthesis.Basic) && !model.Fit(Limb.Head,Prosthesis.Basic),"only amputated limbs accept fittings");
    foreach(var side in new[]{Limb.LeftArm,Limb.RightArm,Limb.LeftLeg,Limb.RightLeg})
    {
        model.Reset();
        model.Sever(side);
        Check(model.Fit(side,Prosthesis.Basic) && model.Lost(side)==1 && model.Bleeding==2,"fitting preserves injury "+side);
        Check((model.State()&TraumaState.Flag(side))==0 && (byte)(Medicine.Pose(model)>>56)==model.Prosthetics,"functional report "+side);
        if(side<=Limb.RightLeg)
        {
            Check(!model.Crawling && model.CanRun && !model.CanJump && model.Speed==.75f,"mechanical gait "+side);
            Check(TraumaState.MetalStep(model.Prosthetics,side==Limb.LeftLeg) &&
                !TraumaState.MetalStep(model.Prosthetics,side!=Limb.LeftLeg) &&
                MotionRules.Limp(model.State(),model.Prosthetics)!=0,"metal on fitted side");
        }
        else
        {
            Check(model.Slots(4)==3 && model.Capacity==3 && !model.CanPickUp(3,false),"mechanical hand slot");
            var testDevice=new GrabbableObject {playerHeldBy=local,useCooldown=1};
            testDevice.UseItemOnClient();
            testDevice.UseItemOnClient();
            Check(testDevice.currentUseCooldown==1.15f && testDevice.useCooldown==1,"cooldown applied once");
        }
        Check(model.Fit(side,Prosthesis.Bionic) && model.CanJump && model.Speed==1 && model.Slots(4)==4 &&
            model.UseTime==1 && !model.BasicLeg,"bionic function "+side);
        Check(model.Fit(side,Prosthesis.None) && (model.State()&TraumaState.Flag(side))!=0,"remove fitting "+side);
    }
    model.Reset();
    model.Sever(Limb.LeftLeg);model.Sever(Limb.RightLeg);
    model.Fit(Limb.RightLeg,Prosthesis.Basic);
    Check(model.Crawling,"one unsupported leg still crawls");
    model.Fit(Limb.LeftLeg,Prosthesis.Bionic);
    model.Sever(Limb.RightArm);model.Sever(Limb.LeftArm);
    model.Fit(Limb.LeftArm,Prosthesis.Basic);
    Check(model.Slots(4)==1 && model.Capacity==1 && model.Utility,"single basic hand after bilateral loss");
    model.Fit(Limb.RightArm,Prosthesis.Bionic);
    Check(model.Slots(4)==3 && !model.Crawling && model.Speed==.75f,"four independent fittings");
    model.Circulate(1,false);
    Check(model.Blood<1,"prosthesis does not stop blood loss");
    round.PassTimeToNextDay();
    Check(model.Prosthetics==0 && model.Blood==1 && !model.Injured && !model.Crawling && model.Slots(4)==4,"day resets all fittings");
    model.Hit(Impact.Fall,32,true,20,25,15);
    Check(model.Legs>0,"new day fracture fixture");
    round.PassTimeToNextDay();
    Check(!model.Injured && model.CanJump && model.Speed==1,"day clears fracture");
}
local.sprintInput.axis=1;
local.Update();
Check(local.rawSprint==1,"sprint action passes through while healthy");
plugin.Body.Sever(Limb.LeftLeg);
Tick();
local.Update();
Check(local.rawSprint==0,"holding shift during crawl suppressed at input");
local.sprintInput.axis=0;
local.Crouch_performed();
Check(local.isCrouching && local.velocity==0, "stationary crawl keeps controller low without propulsion");
{
    float fastest=0,slowest=10,drift=0;
    for(int frame=0;frame<100;frame++)
    {
        Time.frameCount++;
        Time.deltaTime=1f/60;
        local.moveInputVector=new Vector2{y=1};
        local.Update();
        fastest=Math.Max(fastest,local.velocity);
        slowest=Math.Min(slowest,local.velocity);
        drift+=local.moveInputVector.x;
        if(Math.Abs(local.velocity-.9f*plugin.Body.Motor.Drive)>.0001f)
            throw new Exception("crawl speed or crouch factor applied twice");
    }
    Check(fastest>1.5f && slowest<.1f && drift<0 && local.movementSpeed==5,"controller pulses and deflects towards absent left leg");
    local.moveInputVector=default;
    Time.frameCount++;
    local.Update();
    Check(local.velocity==0,"releasing movement stops drive");
}
int beforeLadder=local.interacts;
local.hoveringOverTrigger=new InteractTrigger { isLadder=true };
local.Interact_performed();
Check(local.interacts==beforeLadder,"crawl blocks climbing ladders");
local.hoveringOverTrigger=null;
plugin.Body.Fit(Limb.LeftLeg,Prosthesis.Basic);
Tick();
int preFitJumps=local.jumps;
local.isSprinting=true;
local.Update();
local.Jump_performed();
Check(!local.isCrouching && local.velocity==7.5f && local.jumps==preFitJumps,"basic leg releases crawl and allows reduced sprint");
plugin.Body.Fit(Limb.LeftLeg,Prosthesis.Bionic);
local.Update();
local.Jump_performed();
Check(local.velocity==10 && local.jumps==preFitJumps+1,"bionic leg restores sprint and jump inputs");
local.isSprinting=false;
plugin.Body.Fit(Limb.LeftLeg,Prosthesis.None);
Tick();
Check(local.isCrouching,"removing leg restores forced crawl");
plugin.Body.Reset();
Tick();
Check(!local.isCrouching,"forced crouch releases on reset");
var retained0=Example(741,"Scrap");
var retained1=Example(742,"Scrap");
var tool=Example(743,"Tool");
local.ItemSlots=new GrabbableObject?[]{retained0,retained1,Example(744,"Scrap"),Example(745,"Scrap")};
local.ItemOnlySlot=tool;
local.SwitchToItemSlot(3);
plugin.Body.Sever(Limb.LeftArm);
Tick(.12f);
Check(HiddenSlot(2) && HiddenSlot(3) && !HiddenIcon(inventoryHud.itemOnlySlotIconFrame),"one hand leaves utility visible");
Check(local.lostItems==2 && local.ItemSlots[2]==null && local.ItemSlots[3]==null,"lost slots spill their actual items");
Check(local.ItemSlots[0]==retained0 && local.ItemSlots[1]==retained1 && local.ItemOnlySlot==tool &&
    local.currentItemSlot==0 && local.synced==0,"remaining slots and selected slot preserved and replicated");
Check(local.NextItemSlot(false)==1 && local.FirstEmptyItemSlot()==-1,"scroll and grab skip missing slots");
plugin.Body.Fit(Limb.LeftArm,Prosthesis.Basic);
Tick();
Check(!HiddenSlot(2) && HiddenSlot(3) && local.FirstEmptyItemSlot()==2 && local.NextItemSlot(false)==2,"basic arm HUD, grab and scroll restore one slot");
plugin.Body.Fit(Limb.LeftArm,Prosthesis.Bionic);
Tick();
Check(!HiddenSlot(3) && local.NextItemSlot(false)==3,"bionic arm restores full HUD and scroll");
plugin.Body.Fit(Limb.LeftArm,Prosthesis.None);
Tick();
local.SwitchToItemSlot(3);
Check(local.currentItemSlot==0, "direct slot shortcut blocked");
local.UseUtilitySlot_performed();
Check(local.currentItemSlot==50 && local.currentlyHeldObjectServer==tool,"one hand retains utility access");
Hold(local,null);
local.ItemOnlySlot=null;
Check(local.FirstEmptyItemSlot(tool)==50,"tool accepted with full remaining pockets");
local.ItemOnlySlot=tool;
local.SwitchToItemSlot(1);
plugin.Body.Sever(Limb.RightArm);
Tick(.1f);
Check(HiddenSlot(0) && HiddenSlot(1) && HiddenSlot(2) && HiddenSlot(3) && HiddenIcon(inventoryHud.itemOnlySlotIconFrame)
    && HiddenIcon(inventoryHud.itemOnlySlotIcon) && HiddenIcon(inventoryHud.utilitySlotKeyText),"no hands hides all pockets and tool key");
Check(local.lostItems==5 && local.ItemOnlySlot==null && Array.TrueForAll(local.ItemSlots,i=>i==null) && !local.isHoldingObject,
    "second arm loss spills pockets and tool exactly once");
local.UseUtilitySlot_performed();
Check(local.currentItemSlot==1 && local.FirstEmptyItemSlot(tool)==-1 && local.NextItemSlot(true)==1, "no hands disables scrolling, utility hotkey and grabbing");
plugin.Body.Reset();
Call("RenderFrame");
Check(!HiddenSlot(0) && !HiddenSlot(1) && !HiddenSlot(2) && !HiddenSlot(3) && !HiddenIcon(inventoryHud.utilitySlotKeyText),"reset restores full inventory HUD");
foreach(var cause in new[]{CauseOfDeath.Snipping,CauseOfDeath.Fan,CauseOfDeath.Blast,CauseOfDeath.Crushing,CauseOfDeath.Mauling,CauseOfDeath.Stabbing,CauseOfDeath.Gravity,CauseOfDeath.Gunshots})
{
    foreach(int damage in new[]{49,50})
    {
        plugin.Body.Reset();
        local.health=100;
        local.DamagePlayer(damage,cause:cause);
        int expected=damage==50 && cause!=CauseOfDeath.Gravity && cause!=CauseOfDeath.Gunshots?1:0;
        Check(plugin.Body.LostLegs+plugin.Body.LostArms==expected,"sever threshold "+cause+" "+damage);
    }
}
plugin.Body.Reset();
local.health=100;
local.DamagePlayer(50,cause:CauseOfDeath.Mauling);
Tick();
Check(plugin.Body.LostLegs+plugin.Body.LostArms==1 && plugin.Body.Bleeding==2,"heavy nonfatal damage removes exactly one limb");
plugin.Body.Reset();
local.health=100;
local.KillPlayer(default,true,CauseOfDeath.Snipping,7);
Tick(.15f);
Check(plugin.Body.Terminal && !local.isPlayerDead && local.deaths==0 && !plugin.Body.Life.Down,"direct fatal snip enters camera phase without blackout");
Check(!spring.Update(local) && !plugin.Body.CanRun && local.FirstEmptyItemSlot()==-1,"terminal player cannot stop Coil-Head, move or grab");
local.DamagePlayer(500,cause:CauseOfDeath.Gravity);
local.KillPlayer(default,true,CauseOfDeath.Snipping);
Tick(3f);
Check(local.health==100 && !local.isPlayerDead && plugin.Body.HeadTime>2.5f,"second hit neither interrupts nor restarts timer");
GUI.labels=0;
Call("OnGUI");
Check(GUI.labels==0,"no countdown before fade");
Tick(1f);
GUI.boxes=0;
Call("OnGUI");
Check(GUI.boxes==1 && !local.isPlayerDead,"full screen fade after 3.5 s");
Tick(2f);
Check(local.isPlayerDead && local.deaths==1 && !plugin.Body.Terminal,"head timer resolves as one vanilla death");
local.isPlayerDead=false;
local.health=100;
Tick();
local.DamagePlayer(100,cause:CauseOfDeath.Fan);
Tick();
Check(plugin.Body.Terminal && local.health==1 && !local.isPlayerDead,"lethal fan damage survives zero HP during timer");
Tick(6.1f);
Check(local.isPlayerDead && local.deaths==2,"fan timer resolves once");
local.isPlayerDead=false;
local.health=100;
Tick();

patientLink.Close();

local.DamagePlayer(20, cause: CauseOfDeath.Gravity);
GameNetworkManager.Instance.localPlayerController = other;
Tick();
Check(!plugin.Body.Injured, "replaced player starts clean");
other.DamagePlayer(20, cause: CauseOfDeath.Gravity);
other.DamagePlayer(80, cause: CauseOfDeath.Gravity);
Tick();
Check(!plugin.Body.Injured, "death clears injury");
other.isPlayerDead=false;
other.health=100;
GameNetworkManager.Instance.localPlayerController=local;
local.health=100;
Tick();
local.KillPlayer(default,true,CauseOfDeath.Strangulation,2);
Check(plugin.Body.Terminal && (plugin.Body.State() & Report.Spring)!=0,"Coil-Head starts delayed spring death");
Tick(6.1f);
Check(local.isPlayerDead,"Coil-Head death resolves");
local.isPlayerDead=false;local.health=100;
Tick();
round.inShipPhase=true;
round.shipHasLanded=false;
Tick();
var legProbe=(Atmosphere)typeof(Plugin).GetField("atmosphere",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(plugin)!;
keys[Key.LeftAlt].isPressed=true;keys[Key.F3].wasPressedThisFrame=true;Tick();
Check(legProbe.Diagnostic && !Native.third,"leg diagnostic independent of third person");
Tick();Check(!legProbe.Diagnostic,"leg diagnostic toggles off");
keys[Key.LeftAlt].isPressed=false;
typeof(Plugin).GetField("testMode", BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(plugin)!.GetType().GetField("Value")!.SetValue(typeof(Plugin).GetField("testMode", BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(plugin),true);
keys[Key.F3].wasPressedThisFrame=true;
Tick();
keys[Key.F3].wasPressedThisFrame=false;
Check(Native.third,"third person test toggles in orbit");
{
    var sales=ShopPrices.Expand(new[]{60,90,45,75},2,7,2);
    Check(sales.Length==9 && sales[7]==45 && sales[8]==75 && sales[0]==60 && sales[2]==100 && sales[6]==100,"store retains both vehicle prices after medical additions");
    Check(ShopPrices.Expand(null,0,6,1)[6]==100,"vehicle stock before first sale");
    Hold(local,null);
    keys[Key.LeftAlt].isPressed=true;
    keys[Key.T].wasPressedThisFrame=true; Tick(); keys[Key.T].wasPressedThisFrame=false;
    Check(Training.Active,"spawn training patient alone");
    World.aimed=true;
    keys[Key.LeftAlt].isPressed=true;
    keys[Key.Digit8].wasPressedThisFrame=true; Tick(); keys[Key.Digit8].wasPressedThisFrame=false;
    Check(Training.Patient.Regional==Report.Lung && plugin.Body.Regional==0,"training lung test stays on target");
    World.aimed=false;
    keys[Key.Digit9].wasPressedThisFrame=true; Tick(); keys[Key.Digit9].wasPressedThisFrame=false;
    Check(plugin.Body.Regional==Report.Pelvis && Training.Patient.Regional==Report.Lung,"regional test redirects when looking away");
    keys.f8Key.wasPressedThisFrame=true;Tick();keys.f8Key.wasPressedThisFrame=false;
    Check(plugin.Body.Life.Air<=.2f && plugin.Body.Bleeding==0,"Alt F8 reproduces low air on self");
    keys[Key.LeftAlt].isPressed=false;
    keys.f9Key.wasPressedThisFrame=true;Tick();keys.f9Key.wasPressedThisFrame=false;
    World.aimed=true;
    keys[Key.LeftAlt].isPressed=true;
    keys[Key.Digit3].wasPressedThisFrame=true;Tick();keys[Key.Digit3].wasPressedThisFrame=false;
    keys[Key.LeftAlt].isPressed=false;
    keys[Key.R].isPressed=true; Tick();
    Check(plugin.Body.Subject=="Training" && (plugin.Body.Exam&Report.LostLeftArm)!=0 && plugin.Body.LostArms==0,"R inspects simulated patient after targeted injury");
    World.aimed=false;
    keys[Key.LeftAlt].isPressed=true;
    keys[Key.Digit4].wasPressedThisFrame=true;Tick();keys[Key.Digit4].wasPressedThisFrame=false;
    keys[Key.LeftAlt].isPressed=false;
    Check(plugin.Body.LostArms==1 && Training.Patient.LostArms==1,"look away redirects injury to self");
    keys.f9Key.wasPressedThisFrame=true;Tick();keys.f9Key.wasPressedThisFrame=false;
    Check(plugin.Body.LostArms==0 && Training.Patient.LostArms==1,"look away resets only self");
    keys[Key.N].wasPressedThisFrame=true;Tick();
    Check(plugin.Body.Crawling && !plugin.Body.CanRun && (plugin.Body.State()&Report.Prone)!=0,"prone posture published");
    World.blocked=true; Tick();
    Check(plugin.Body.Crawling && local.isCrouching,"low ceiling prevents standing");
    World.blocked=false;
    Tick();keys[Key.N].wasPressedThisFrame=false;
    Check(!plugin.Body.Crawling,"stand up from voluntary crawl");
    World.aimed=true;
    keys[Key.R].isPressed=false;
    var dressing24=Give(local,Supply.Bandage);
    local.ActivateItem_performed(); Tick(1f); Check(plugin.Body.Progress>.45f && plugin.Body.Progress<.55f,"training bar half filled"); Tick(1.3f);
    Check(!dressing24.IsSpawned && Training.Patient.Bleeding==1,"practice uses actual held bandage on heavy wound");
    Hold(local,null);
    keys.f5Key.wasPressedThisFrame=true;Tick();keys.f5Key.wasPressedThisFrame=false;
    Check(Training.Patient.Life.Down && !plugin.Body.Life.Down,"practice unconscious patient");
    keys[Key.U].isPressed=true;Tick(2.7f);keys[Key.U].isPressed=false;
    Check(!Training.Patient.Life.Down,"wake simulated teammate");
    keys.f9Key.wasPressedThisFrame=true;Tick();keys.f9Key.wasPressedThisFrame=false;
    Check(Training.Patient.LostArms==0,"reset practice patient");
    round.connectedPlayersAmount=1;Tick();round.connectedPlayersAmount=0;World.aimed=false;
    Check(!Training.Active,"remove training patient when guest joins");
}
keys[Key.LeftAlt].isPressed=true;
keys[Key.Digit1].wasPressedThisFrame=true;
Tick();
Check(plugin.Body.Crawling,"top row shortcut runs before landing");
round.inShipPhase=false;
keys[Key.Digit1].wasPressedThisFrame=false;
Tick();
Check(plugin.Body.Crawling,"descent does not reset session state");
GameNetworkManager.Instance.localPlayerController = null;
Tick();
Call("OnDestroy");
Check(Plugin.Instance == null, "unload");
{
    var model=new TraumaState();
    for(int i=0;i<20;i++)
    {
        var zone=(Site)i;
        model.Details[zone]=(Lesion)(1+i%5);
    }
    for(int i=0;i<20;i++) Check(model.Details[(Site)i]==(Lesion)(1+i%5),"independent anatomy bits "+(Site)i);
    model.Reset();
    Check(!model.Details.Any,"reset clears both anatomy words");
    Check(Anatomy.Grade(5,20)==Lesion.Bruise && Anatomy.Grade(16,20)==Lesion.Dislocation &&
        Anatomy.Grade(20,20)==Lesion.Hairline && Anatomy.Grade(32,20)==Lesion.Fracture &&
        Anatomy.Grade(40,20)==Lesion.Shattered,"progression of impact grades");
    model.Detail(Site.RightFoot,Lesion.Dislocation);
    Check(!model.CanRun && model.Speed<.4f,"dislocated foot affects movement");
    model.ApplyCare(Care.RightLeg);
    Check(model.Speed==.7f && model.Details[Site.RightFoot]==Lesion.Dislocation,"support does not heal foot");
    model.Detail(Site.RightHand,Lesion.Fracture);
    Check(model.GripPenalty>.1f && !model.Advance(Care.Bandage,2,true),"hand injury extends care");
    model.Sever(Limb.RightArm);
    Check(model.GripPenalty==0 && model.Details[Site.RightHand]==0,"no hidden injury after loss");
    model.Reset();
    model.Localize(CauseOfDeath.Blast,40,Site.None);
    Check(model.Sight>0 && model.Hearing>0,"blast impairs sight and hearing");
    model.Circulate(25,false);
    Check(model.Sight==0 && model.Hearing>0,"independent sensory recovery");
    model.Circulate(26,false);
    Check(model.Hearing==0 && !model.Details.Any,"hearing recovers");
    model.Detail(Site.Neck,Lesion.Bruise);
    Check(model.BreathCost>1,"neck affects breathing");
    model.Detail(Site.Abdomen,Lesion.Fracture);
    Check((model.State()&Report.Internal)!=0,"severe abdominal injury opens internal bleeding");
    model.ApplyCare(Care.Ship);
    Check(!model.Injured && !model.Details.Any && model.BreathCost==1,"ship clears regional injuries");
}
{
    var trauma=new TraumaState();
    trauma.Injure(RegionalInjuries.FromDamage(CauseOfDeath.Crushing,false,null,42));
    Check((trauma.State()&Report.Internal)!=0 && trauma.BreathCost>1,"crush injury affects ribs and blood");
    trauma.Hit(Impact.Wound,20,true,10,10,10);
    trauma.ApplyCare(Care.Pressure);
    trauma.Circulate(10,false);
    Check(trauma.Bleeding==0 && Math.Abs(trauma.Blood-.97f)<.001f,"dressing stops only external bleeding");
    trauma.Injure(Report.Pelvis|Report.Lung|Report.Concussion);
    Check(!trauma.CanRun && trauma.Speed<.6f && trauma.BreathCost>1.5f,"pelvis and lung effects stack");
    Check(FieldSession.Select(trauma.State(),false)==Rescue.Support,"pelvic injury supports rescue");
    Check(((Report)(int)trauma.State() & Report.All & RegionalInjuries.Mask)==RegionalInjuries.Mask,"all injury flags survive packet conversion");
    trauma.Circulate(45,false);
    Check((trauma.State()&Report.Concussion)==0 && (trauma.State()&Report.Pelvis)!=0,"concussion resolves independently");
    trauma.ApplyCare(Care.Ship);
    Check(trauma.CanRun && trauma.BreathCost==1 && !trauma.Injured && trauma.Blood<1,"ship addresses regional trauma without instant transfusion");
    Check(RegionalInjuries.FromDamage(CauseOfDeath.Crushing,false,Limb.LeftArm,60)==0,"isolated arm hit does not injure torso");
}
{
    var used=new System.Collections.Generic.List<int>();
    GeometryIndex.Collect(new[]{new[]{3,1,2},new[]{2,3,4}},new bool[5],used);
    Check(used.Count==4 && used[0]==3 && used[3]==4,"pose only transforms referenced vertices across submeshes");
    GeometryIndex.Collect(new[]{new[]{2,2,2}},new bool[5],used);
    Check(used.Count==1 && used[0]==2,"pose invalidates old indices after loss");
    if(Environment.GetEnvironmentVariable("LT_BENCH")=="1")
    {
        var points=new System.Numerics.Vector3[7998];
        var tris=new int[1944*3];
        for(int i=0;i<points.Length;i++) points[i]=new(i*.002f,i*.003f,i*.001f);
        for(int i=0;i<tris.Length;i++) tris[i]=(i*17)%1856;
        GeometryIndex.Collect(new[]{tris},new bool[points.Length],used);
        var mat=System.Numerics.Matrix4x4.CreateRotationX(.75f);
        float TransformPoint(int i)=>System.Numerics.Vector3.Transform(points[i],mat).Y;
        foreach(bool indexed in new[]{false,true,false,true})
        {
            float sum=0;
            var timer=System.Diagnostics.Stopwatch.StartNew();
            long before=GC.GetAllocatedBytesForCurrentThread();
            for(int frame=0;frame<3000;frame++)
            {
                if(indexed) foreach(int i in used) sum+=TransformPoint(i);
                else for(int i=0;i<points.Length;i++) sum+=TransformPoint(i);
            }
            long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            timer.Stop();
            Console.WriteLine($"Pose indexed={indexed} ms={timer.Elapsed.TotalMilliseconds:F2} allocated={bytes} sum={sum}");
        }
    }
}
if (args.Length != 0) new SvgPanel().Save(args[0]);
{
    var dose=new TraumaState();
    dose.Hit(Impact.Fall|Impact.Wound,32,true,20,25,15);
    dose.ApplyCare(Care.Epinephrine);
    Check(dose.FeltPain==0 && dose.CanRun && dose.Speed==1 && dose.Legs>0,"surge masks pain without healing");
    Check(TraumaState.Indicated(Care.Epinephrine,dose.State(),dose.Monitor),"monitor permits repeat doses");
    Check(!dose.Circulate(66,false) && dose.Blood<.45f,"low blood deferred");
    dose.Life.Tick(34.99f,false,false,false,false,200,1,2);
    Check(dose.Life.Stimulated && dose.Life.Surge<.02f,"safe surge lasts 35s");
    dose.Life.Tick(.02f,false,false,false,false,200,1,2);
    Check(dose.Life.Rebound && dose.Life.Pulse>=170 && !dose.CanRun && dose.Circulate(.01f,false),"crash restores blood loss threshold");
    dose.Life.Tick(20,false,false,false,false,200,1,2);
    Check(!dose.Life.Rebound,"crash ends");
    dose.Reset();dose.Sever(Limb.LeftLeg);dose.Life.Inject();
    Check(!dose.CanRun && dose.Speed<.25f,"no sprint on missing leg");
    dose.Life.Obstructed=true;dose.Life.Tick(34,false,false,false,false,18,0,0);
    Check(!dose.Life.Down && dose.Life.DeferAir,"deferred air blackout");
    dose.Life.Tick(1,false,false,false,false,18,0,0);
    Check(dose.Life.Down,"air blackout at expiry");
    var near38=new Vitals();var far38=new Vitals();var wall38=new Vitals();
    near38.FlashTrauma(1,1,true,false);far38.FlashTrauma(16,-1,true,false);wall38.FlashTrauma(1,1,false,false);
    Check(near38.Bleach>wall38.Bleach && near38.Acoustic>far38.Acoustic && near38.Diplopia>0 && wall38.Diplopia==0,"blast attenuation");
    near38.Tick(8,false,false,false,false,30,0,0);
    Check(near38.Bleach==0 && near38.Acoustic>0 && near38.Diplopia==0,"hearing recovers after sight");
    near38.Tick(4,false,false,false,false,30,0,0);
    Check(near38.Acoustic==0,"ringing clears");
    int signal=75|(100<<8)|(99<<22);
    foreach(var surface in new[]{CotSurface.Vinyl,CotSurface.Plastic,CotSurface.Film,
        CotSurface.Chrome,CotSurface.Enamel,CotSurface.Steel})
    {
        bool valid=true;
        float gloss=0,minRelief=1,maxRelief=-1,minMetal=1,maxMetal=0;
        const int n=64;
        for(int i=0;i<n*n;i++)
        {
            var px=CotPattern.Sample(surface,0x193E5E,i%n,i/n,n);
            valid&=px.ao>=0 && px.ao<=1 && px.metal>=0 && px.metal<=1 && px.smooth>=0 && px.smooth<=1;
            gloss+=px.smooth;
            minRelief=Math.Min(minRelief,px.height);maxRelief=Math.Max(maxRelief,px.height);
            minMetal=Math.Min(minMetal,px.metal);maxMetal=Math.Max(maxMetal,px.metal);
        }
        Check(valid && maxRelief>minRelief,"cot HDRP mask range and relief "+surface);
        if(surface==CotSurface.Vinyl)
            Check(Math.Abs(gloss/(n*n)-.32f)<.025f && maxMetal==0,"matte nonmetallic vinyl");
        if(surface==CotSurface.Enamel)
            Check(maxMetal-minMetal>.6f,"exposed metal in chipped paint");
    }
    var edge42=CotPattern.Sample(CotSurface.Vinyl,0x193E5E,0,256,512);
    var mid42=CotPattern.Sample(CotSurface.Vinyl,0x193E5E,256,256,512);
    Check(edge42.ao<mid42.ao && mid42==CotPattern.Sample(CotSurface.Vinyl,0x193E5E,256,256,512),
        "vinyl folds darken without changing between builds");
    foreach(int id in new[]{CotPrint.Bay,CotPrint.Pump,CotPrint.Blood})
    {
        var print=CotPrint.Draw(id);
        Check(print.pixels.Length==print.width*print.height &&
            Array.Exists(print.pixels,p=>p>0xD00000) && Array.Exists(print.pixels,p=>p<0x200000),
            "complete high contrast print "+id);
    }
    var suit421=new ContactBlood{Legs=1,Torso=.8f,Fresh=1};
    var coverage421=ContactBlood.Coverage(suit421.Packed);
    suit421.Age(20,false);
    Check(coverage421==ContactBlood.Coverage(suit421.Packed) && coverage421>>32==255,
        "aging alone keeps boot and suit composite stable");
    suit421.Age(.5f,true);
    Check(coverage421!=ContactBlood.Coverage(suit421.Packed),"washing invalidates suit composite");
    suit421.Age(2,true);
    Check(ContactBlood.Coverage(suit421.Packed)==0,"clean suit restores original material");
    var screen=new BedsideSignal();
    screen.Update(Cases.NoId,signal,3,1);
    Check(!screen.Live && screen.Bpm==0 && screen.Charges==3,"empty bed ignores stale patient");
    screen.Update(0,signal,2,.1f);
    Check(screen.Live && screen.Bpm==75 && screen.Oxygen==99 && screen.Beat==0,"host patient live values");
    screen.Update(0,signal,2,.264f);
    Check(screen.Trace(0)>.95f && screen.Trace(.12f)<.2f,"bedside trace runs at live pulse");
    screen.Update(0,150|(87<<8)|(72<<22),2,.2f);
    Check(screen.Oxygen==72 && screen.Bpm==150 && screen.State==TraceState.Critical &&
        Math.Abs(screen.Beat-.83)<.001,"live pulse change without phase jump");
    screen.Update(2,signal,7,1);
    Check(screen.Beat==0 && screen.Charges==6,"new patient resets trace and caps bars");
    screen.Update(2,0,-1,.1f);
    Check(!screen.Live && screen.Charges==0 && screen.Trace(0)==0,"missing packet clears readout");
    screen.Update(2,90<<22,1,.1f);
    Check(screen.Live && screen.State==TraceState.Flat && screen.Oxygen==90,"zero pulse distinct from standby");
    Check(Math.Abs(BedProfile.Height(-1.11f)-BedProfile.Surface-.53171)<.001 &&
        BedProfile.Height(0)==BedProfile.Surface,"backrest slope and level seat");
    Check(BedProfile.Height(BedProfile.Knee)>BedProfile.Height(0) &&
        BedProfile.Height(1.14f)<BedProfile.Height(BedProfile.Knee),"articulated knee and heel profiles");
    Check(Cardiac.Classify(Report.Active,signal,0,false)==TraceState.Normal && Cardiac.Classify(0,0,0,false)==TraceState.NoSignal,"monitor availability");
    Check(Cardiac.Classify(Report.Active,signal,StressStage.Panic,false)==TraceState.Fast &&
        Cardiac.Classify(Report.Active,170|(51<<8)|(89<<22),0,false)==TraceState.Critical,"critical priority");
    Check(Cardiac.Classify(Report.Active|Report.Down,signal,0,false)==TraceState.Flat &&
        Cardiac.Classify(0,0,0,true)==TraceState.Flat && Cardiac.Wave(TraceState.Flat,.33)==0,"flatline states");
    Check(Cardiac.Wave(TraceState.Normal,.33)>Cardiac.Wave(TraceState.Critical,.33),"QRS amplitude");
}

{
    var t=new TraumaState();
    var v=t.Life;
    void Advance(float dt)=>v.Tick(dt,false,false,false,false,1000,0,0);
    Check(Vitals.StageFor(1.1f)==1 && Vitals.StageFor(1.101f)==2 &&
          Vitals.StageFor(2.1f)==2 && Vitals.StageFor(2.101f)==3,"dose thresholds inclusive");
    v.Inject();
    Check(v.AdrenalineLoad==1 && v.Toxicity==1 && v.Surge==35,"single dose");
    Advance(35);
    Check(v.Crash==20 && v.TakeStrain()==0,"safe crash");
    Advance(55);
    v.Inject();
    Check(v.Toxicity==1 && Math.Abs(v.AdrenalineLoad-1.1f)<.001f,"90s threshold");
    Advance(10);
    Check(Math.Abs(v.AdrenalineLoad-.9f)<.001f,"independent clearance");
    Advance(90);
    Check(v.AdrenalineLoad==0,"complete clearance");
    v.Inject(); Advance(2); v.Inject();
    Check(v.Acute && v.Pulse>=195 && v.Pulse<=220 && v.Ringing>0 && v.AirBurn>2,"acute response");
    Check(TraumaState.DoseStage(t.Monitor)==2 && Medicine.Readout(Supply.Scanner,t.Monitor,t.State(),default).Contains("STRAIN"),"scanner strain");
    Check(Cardiac.Classify(t.State(),t.Monitor,StressStage.Calm,false)==TraceState.Arrhythmia,"toxic ECG");
    Advance(35);
    Check(v.Crash==35 && v.TakeStrain()==20 && v.TakeStrain()==0,"strain damage once");
    Advance(35);
    Check(!v.Rebound && v.Toxicity==0,"severe crash clears");
    t.Reset();v.Inject();Advance(35);v.Inject();
    Check(v.Acute && !v.Rebound,"repeat during crash");
    v.Inject();Advance(4);v.Inject();
    Check(v.Critical && v.Surge==1 && v.Pulse>=230 && v.AdrenalineLoad>3,"fourth does not postpone arrest");
    Advance(1);
    Check(v.Down && v.Arrest && v.Pulse==0 && v.TakeStrain()==40 && v.TakeStrain()==0,"arrest damage once");
    Check(TraumaState.Warning(t.Monitor).Contains("ARREST") && !TraumaState.Indicated(Care.Wake,t.State(),t.Monitor),"arrest warning");
    Advance(120);v.Wake();t.ClinicalStep(1,false);
    Check(v.Down && v.AdrenalineLoad==0,"requires completed cot course");
    t.ClinicalStep(1,true);
    Check(!v.Down && v.Pulse>0 && !v.Arrest,"cot restores circulation");
    v.Inject();v.Inject();v.Inject();Advance(5);t.Reset();
    Check(!v.Down && v.AdrenalineLoad==0 && v.TakeStrain()==0 && v.Toxicity==0,"new day clears overdose");
}

PassOne.Run(Check);
PassThree.Run(Check);
Console.WriteLine($"{count} checks passed");
