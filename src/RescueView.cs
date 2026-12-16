using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

internal sealed partial class FieldSession
{
    internal sealed class Exam
    {
        internal ulong target;
        internal Site site;
        internal float expires,started,blend;
        internal bool touched;
    }
    internal readonly Dictionary<ulong,Exam> exams=new();
    internal readonly Dictionary<ulong,Packet> boards=new();

    internal int stock=3;
    float finish,nextBed;
    internal float progress;
    internal bool Unfolded(ulong actor)=>boards.ContainsKey(actor);
    internal static Vector3 Bed=>MedicalCot.Bed;
    internal static Vector3 Station=>MedicalCot.Station;
    internal bool Eligible(ulong id)=>Passenger(id,out _) || cot==id ||
        (Read(id)&(Report.Down|Report.Prone|Report.LostLegs))!=0;

    partial void HandleRescue(ulong sender,Packet p)
    {
        var who=World.Player(sender);
        if(who==null || (Read(sender)&Report.Active)==0 || !members.TryGetValue(sender,out var m) || (m.State&Report.Active)==0) return;
        var action=(RescueAction)p.Data;
        if(action==RescueAction.Leave && cot==sender && (m.State&Report.Down)==0){EndBed(false);return;}
        if((m.State&(Report.Down|Report.Head))!=0 || Webbed(sender)) return;
        if(action==RescueAction.Inspect)
        {
            if(exams.TryGetValue(sender,out var old) && old.expires-Time.time>.36f && old.target==p.Peer && (int)old.site==p.Arg) return;
            var target=World.Player(p.Peer);
            if(target==null || sender==p.Peer || who.isHoldingObject || BusyWithCarry(sender) ||
                cot==sender || (uint)p.Arg>=(uint)Site.None || (!Eligible(p.Peer) && TraumaState.Covered((byte)(Pose(p.Peer)>>56))==0) ||
                !World.WithinReach(sender,p.Peer) || Vector3.Distance(who.transform.position,target.transform.position)>2.2f) return;
            Announce(new Packet{Op=Op.RescueAction,Data=p.Data,Actor=sender,Peer=p.Peer,Arg=p.Arg});
        }
        else if(action==RescueAction.Fold && !BusyWithCarry(sender) && Held(Cases.Held(who))==Supply.Stretcher)
        {
            bool open=!Unfolded(sender);
            Vector3 at=who.transform.position+who.transform.forward*1.13f;
            RaycastHit hit=default;
            if(open && (!Physics.Raycast(at+Vector3.up,Vector3.down,out hit,1.8f,
                StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore) ||
                hit.normal.y<.7f || !World.WithinReach(sender,hit.point+Vector3.up*.15f))) return;
            if(open) at=hit.point+Vector3.up*.08f;
            Announce(new Packet{Op=Op.RescueAction,Data=p.Data,Actor=sender,Arg=open?1:0,Point=at,Stock=(int)who.transform.eulerAngles.y});
        }
        else if(action==RescueAction.Admit && MedicalCot.Available && cot==Cases.NoId && stock>0 && World.OnShip(sender)
            && World.WithinReach(sender,Bed) && World.OnShip(p.Peer) && World.WithinReach(p.Peer,Bed)
            && (Read(p.Peer)&Report.Active)!=0 && members.TryGetValue(p.Peer,out var patient) && (patient.State&(Report.Injured|Report.Loss|Report.Down|Report.LowAir|Report.Blood))!=0
            && (sender==p.Peer && !BusyWithCarry(sender) || (riders.TryGetValue(p.Peer,out var lead) && lead==sender) ||
                (sender!=p.Peer && !BusyWithCarry(p.Peer) && !BusyWithCarry(sender) && World.WithinReach(sender,p.Peer))))
        {
            if(BusyWithCarry(p.Peer)) Release(p.Peer);
            stock--; cot=p.Peer; finish=Time.time+20;
            SendBed(0);
        }
        else if(action==RescueAction.Restock && MedicalCot.Available && World.OnShip(sender) && World.WithinReach(sender,Station) &&
            stock<6 && supplies.TryGetValue(Cases.Id(Cases.Held(who)),out var bag) && bag.Data==(int)Supply.BloodBag)
        {
            stock++; drops.Remove(bag.Arg);
            Announce(new Packet{Op=Op.RescueAction,Data=p.Data,Actor=sender,Arg=bag.Arg,CaseId=bag.Peer,Stock=stock});
        }
    }

    void SendBed(int code)=>Announce(new Packet{Op=Op.RescueAction,Data=(int)RescueAction.Bed,
        Peer=cot,Arg=code,Stock=stock,Point=new Vector3(Mathf.Clamp01(1-(finish-Time.time)/20),0,0)});
    void EndBed(bool success)
    {
        SendBed(success?1:-1);
        cot=Cases.NoId;
    }
    partial void ReceiveRescue(Packet p)
    {
        switch((RescueAction)p.Data)
        {
            case RescueAction.Inspect:
                if(!exams.TryGetValue(p.Actor,out var e) || e.target!=p.Peer || e.site!=(Site)p.Arg || e.expires<Time.time)
                    exams[p.Actor]=e=new Exam{target=p.Peer,site=(Site)p.Arg,started=Time.time};
                e.expires=Time.time+.45f;
                if(p.Peer==Id) observedUntil=Time.time+1;
                break;
            case RescueAction.Fold:
                if(p.Arg==1) boards[p.Actor]=p;
                else {boards.Remove(p.Actor);TraumaWorld.HideStretcher(BoardKey(p.Actor));}
                break;
            case RescueAction.Restock:
                stock=p.Stock;
                var player=World.Player(Id);
                if(player!=null && p.Actor==Id && Cases.Id(Cases.Held(player))==p.CaseId) Native.Consume(player);
                Forget(p.Arg);
                break;
            case RescueAction.Bed:
                stock=p.Stock;
                progress=p.Point.x;
                if(p.Peer==Id && p.Arg==1) body.ClinicalStep(0,true);
                cot=p.Arg==0?p.Peer:Cases.NoId;
                bool entering=!body.OnCot && cot==Id;
                body.OnCot=cot==Id;
                if(body.OnCot)
                {
                    body.Cancel();
                    body.ClinicalStep(0,false);
                    // The standing controller cannot walk through the solid base.
                    // Snap only on the host-approved admission, never on a progress packet.
                    if(entering && MedicalCot.Available && World.Player(Id) is PlayerControllerB admitted)
                        admitted.TeleportPlayer(Bed+Vector3.up*.045f);
                }
                break;
        }
    }
    internal static ulong BoardKey(ulong id)=>ulong.MaxValue-100-id;
    readonly List<ulong> folding=new();
    partial void ForgetRescuer(ulong id)
    {
        exams.Remove(id);
        folding.Clear();
        foreach(var pair in exams) if(pair.Value.target==id) folding.Add(pair.Key);
        foreach(var actor in folding) exams.Remove(actor);
        if(!wire.Server) return;
        if(boards.ContainsKey(id)) Announce(new Packet{Op=Op.RescueAction,Data=(int)RescueAction.Fold,Actor=id});
        if(cot==id) EndBed(false);
    }
    partial void ReplayBay(ulong id)
    {
        foreach(var board in boards.Values) Reply(id,board);
        Reply(id,new Packet{Op=Op.RescueAction,Data=(int)RescueAction.Bed,Peer=cot,Stock=stock,Arg=cot==Cases.NoId?-1:0});
    }
    partial void StationTick()
    {
        if(wire.Server && Time.time>=nextBed)
        {
            nextBed=Time.time+.25f;
            folding.Clear();
            foreach(var pair in boards)
            {
                var actor=World.Player(pair.Key);
                if(actor==null || BusyWithCarry(pair.Key) || Held(Cases.Held(actor))!=Supply.Stretcher ||
                    Vector3.Distance(actor.transform.position,pair.Value.Point)>2.5f) folding.Add(pair.Key);
            }
            foreach(var actor in folding) Announce(new Packet{Op=Op.RescueAction,Data=(int)RescueAction.Fold,Actor=actor});
            if(cot!=Cases.NoId)
            {
                if(!MedicalCot.Available || !World.OnShip(cot) || !World.WithinReach(cot,Bed) || (Read(cot)&Report.Active)==0) EndBed(false);
                else if(Time.time>=finish) EndBed(true);
                else SendBed(0);
            }
        }
        ClientTreatment();
    }
    internal void ClientTreatment()
    {
        if(body.OnCot && MedicalCot.Available)
        {
            body.ClinicalStep(Time.deltaTime,false);
            var p=World.Player(Id);
            if(p!=null && p.thisController!=null && p.thisController.enabled)
                p.thisController.Move(Vector3.ClampMagnitude(Bed+Vector3.up*.02f-p.transform.position,Time.deltaTime*6));
        }
    }
    partial void ClearRescue()
    {
        foreach(var b in boards.Keys) TraumaWorld.HideStretcher(BoardKey(b));
        boards.Clear();exams.Clear();body.OnCot=false;
        Plugin.Instance?.EndRescue();
    }
    partial void HearExam(Packet p)
    {
        if(exams.TryGetValue(Id,out var e) && e.target==p.Actor && e.expires>Time.time &&
            Examination.Zone(e.site)==CheckZone.Mask) Plugin.Instance?.ExamBreath(p.Data);
    }
}
internal sealed partial class Trails
{
    internal void Gloves(Report state)
    {
        if((state&Report.LostLeftArm)==0) contact.Stain(ref contact.Left,.65f,1);
        if((state&Report.LostRightArm)==0) contact.Stain(ref contact.Right,.65f,1);
    }
}

public sealed partial class Plugin
{
    GameObject? mist;
    AudioSource? scope;
    AudioClip? beat,ouch;
    readonly Dictionary<int,AudioClip> airSounds=new();
    float nextProbe,nextPulse,mistUntil;
    Material? vapour;
    ulong sampled=Cases.NoId;
    Site sampledSite;
    int sampleFrame;
    bool sampling;
    ulong focus=Cases.NoId;
    Site region;
    bool physical;
    partial void RescueInput(PlayerControllerB p, FieldSession link, bool interact, ref bool handled)
    {
        if(!link.HostTraces) link.ClientTreatment();
        physical=false; sampling=false;
        if(Body.OnCot)
        {
            grid.Close();
            handled=true; showPanel=false;
            prompt=$"MEDICAL COT   {link.progress:P0}   [{liftKey.Value}] Leave";
            if(interact) link.SendRescue(RescueAction.Leave);
            return;
        }
        if(!showHud || grid.Open || Body.Web>0 || ShipBuildModeManager.Instance?.InBuildMode==true) return;
        if(MedicalCot.Available && p.isInHangarShipRoom && !showPanel && (p.transform.position-FieldSession.Bed).sqrMagnitude<5f &&
            Vector3.Dot(p.gameplayCamera.transform.forward,(FieldSession.Bed-p.gameplayCamera.transform.position).normalized)>.87f)
            Notify($"[{liftKey.Value}] Medical cot / bloodbag refill   {link.stock}/6");
        if(MedicalCot.Available && p.isInHangarShipRoom)
        {
            bool refill=link.Held(Cases.Held(p))==Supply.BloodBag && World.WithinReach(link.Id,FieldSession.Station);
            bool near=World.WithinReach(link.Id,FieldSession.Bed);
            if(interact && (near || refill))
            {
                var target=World.Aim(p,link);
                ulong id=target!=null?target.actualClientId:link.Id;
                if(link.CarriedPatient(link.Id,out var cargo)) id=cargo;
                if((refill || near && !Body.Carried && (id!=link.Id || !Body.Occupied) && link.cot==Cases.NoId &&
                   (link.Read(id)&(Report.Injured|Report.Loss|Report.Down|Report.LowAir|Report.Blood))!=0))
                {
                    handled=true;
                    if(!refill && link.stock==0) Notify("Station empty / buy bloodbag");
                    else link.SendRescue(refill?RescueAction.Restock:RescueAction.Admit,id);
                    return;
                }
            }
        }
        if(!showPanel || p.isHoldingObject || Body.Occupied || Body.Carried)
        { focus=Cases.NoId;return; }
        sampling=true;
        bool posed=sampleFrame+1==Time.frameCount && sampled!=Cases.NoId;
        var patient=posed?World.Player(sampled):World.Aim(p,link);
        if(patient==null || (!link.Eligible(patient.actualClientId) && TraumaState.Covered((byte)(link.Pose(patient.actualClientId)>>56))==0) ||
            Vector3.Distance(p.transform.position,patient.transform.position)>2.2f) {focus=Cases.NoId;return;}
        if(focus!=patient.actualClientId || Time.time>=nextProbe)
        {
            bool change=focus!=patient.actualClientId;
            focus=patient.actualClientId;
            if(change || region==Site.None || Vector3.Angle(look,p.gameplayCamera.transform.forward)>2)
            {
                look=p.gameplayCamera.transform.forward;
                region=posed?sampledSite:World.AimSite(p,patient);
            }
            nextProbe=Time.time+.16f;
            if(region!=Site.None) link.SendRescue(RescueAction.Inspect,focus,(int)region);
        }
        if(region==Site.None || (Body.LostArms==2 && Examination.Zone(region)!=CheckZone.Chest)) return;
        physical=true;showPanel=false;
        prompt=Examination.Zone(region) switch { CheckZone.Mask=>"Checking airflow",CheckZone.Chest=>"Listening to pulse",_=>"Checking "+region };
        string devices=TraumaState.Devices((byte)(link.Pose(focus)>>56));
        if(devices!="") prompt+=" / "+devices;
        int reading=link.Reading(focus);
        if(TraumaState.DoseStage(reading)>=2) prompt+=" / "+TraumaState.Warning(reading);
        handled=true;
    }
    Vector3 look;

    partial void DrawRescue(FieldSession link)
    {
        if(owner==null || StartOfRound.Instance?.elevatorTransform==null) return;
        MedicalCot.Display(link,Body);
        foreach(var board in link.boards)
            TraumaWorld.DrawStretcher(FieldSession.BoardKey(board.Key),board.Value.Point,Quaternion.Euler(0,board.Value.Stock,0),2.1f);
        if(MedicalCot.Available && link.cot!=Cases.NoId && World.Player(link.cot) is PlayerControllerB resting) rig.RestPatient(resting);
        if(sampling)
        {
            sampleFrame=Time.frameCount;
            sampled=rig.SelectSite(owner,link,out sampledSite);
        }
        foreach(var player in StartOfRound.Instance.allPlayerScripts)
        {
            if(player==null || !player.isPlayerControlled || player.isPlayerDead) continue;
            var id=player.actualClientId;
            if(link.CarriedPatient(id,out var rider) && link.Mode(id) is LethalTrauma.Rescue.Litter or LethalTrauma.Rescue.Stretcher &&
                World.Player(rider) is PlayerControllerB passenger)
            {
                var helper=World.Player(link.Partner(id));
                rig.Handle(player,passenger,helper);
                if(helper!=null) rig.Handle(helper,passenger,player);
            }
        }
        bool listen=false, fog=false;
        foreach(var pair in link.exams)
        {
            var e=pair.Value;
            bool mine=pair.Key==link.Id;
            bool live=e.expires>Time.time && (!mine || physical && focus==e.target);
            e.blend=Mathf.MoveTowards(e.blend,live?1:0,Time.deltaTime*4);
            if(e.blend<=0) continue;
            var rescuer=World.Player(pair.Key);
            var patient=World.Player(e.target);
            if(rescuer==null || patient==null) continue;
            var zone=Examination.Zone(e.site);
            var point=rig.Examine(rescuer,patient,e.site,e.blend,mine);
            var flags=link.Read(e.target);
            float elapsed=Time.time-e.started;
            if(zone==CheckZone.Touch && live && elapsed>.28f)
            {
                if(Examination.Pain(e.site,link.Details(e.target),flags))
                {
                    rig.Recoil(patient,elapsed-.28f);
                    if(!e.touched && InhaleGain>0)
                    {
                        if(ouch==null) ouch=Clip("LT exam pain",Acoustics.Suit(SuitCue.Pain));
                        AudioSource.PlayClipAtPoint(ouch,point,.23f*InhaleGain);
                    }
                }
                if(mine && !e.touched && Examination.Wet(e.site,Medicine.Wound(link.Pose(e.target)),flags)) trails.Gloves(Body.State());
                e.touched=true;
            }
            if(!mine || !live || zone==CheckZone.Touch) continue;
            listen=true;
            if(scope==null)
            {
                scope=new GameObject("LT exam stethoscope").AddComponent<AudioSource>();
                scope.spatialBlend=1;scope.minDistance=1.5f;scope.maxDistance=3;scope.dopplerLevel=0;
            }
            scope.transform.position=point;
            int value=link.Reading(e.target), bpm=value&255;
            if(zone==CheckZone.Chest && bpm>0 && Time.time>=nextPulse)
            {
                nextPulse=Time.time+60f/bpm;
                if(beat==null) beat=Clip("LT cardiac",BreathSound.Foley(-1));
                scope.PlayOneShot(beat,Examination.Strength(value)*BeatGain);
            }
            if(zone==CheckZone.Mask && Time.time<mistUntil && ((value>>22)&127)>=75)
            {
                fog=true;
                if(mist==null)
                {
                    mist=GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    mist.name="LT visor breath";
                    mist.GetComponent<Collider>().enabled=false;
                    var renderer=mist.GetComponent<Renderer>();
                    vapour=new Material(World.Surface(0xB8CECE)!);
                    vapour.SetFloat("_SurfaceType",1);
                    vapour.SetColor("_BaseColor",new Color(.72f,.82f,.83f,.32f));
                    UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(vapour);
                    renderer.sharedMaterial=vapour;
                    renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
                }
                mist.SetActive(true);
                mist.transform.position=point+Vector3.up*.13f;
                mist.transform.localScale=new Vector3(.19f,.018f,.095f)*Mathf.Sin((mistUntil-Time.time)*Mathf.PI/.8f);
            }
        }
        if(!fog && mist!=null) mist.SetActive(false);
        if(!listen && scope!=null && scope.isPlaying) scope.Stop();
    }
    static AudioClip Clip(string name,float[] samples)
    {
        var clip=AudioClip.Create(name,samples.Length,1,BreathSound.Rate,false);
        clip.SetData(samples,0);return clip;
    }
    internal void ExamBreath(int data)
    {
        if(!physical || scope==null || Examination.Zone(region)!=CheckZone.Mask) return;
        var kind=BreathEvent.Kind(data);
        if(kind>=Breath.Hold) {scope.Stop();return;}
        int key=data&255;
        if(!airSounds.TryGetValue(key,out var clip))
            airSounds[key]=clip=Clip("LT exam "+kind,BreathSound.Airflow(kind,BreathEvent.Force(data)));
        scope.PlayOneShot(clip,InhaleGain);
        if(kind!=Breath.Inhale) mistUntil=Time.time+.8f;
    }
    partial void ClearRescueView()=>EndRescue();
    internal void EndRescue()
    {
        if(scope!=null) Object.Destroy(scope.gameObject);
        Object.Destroy(vapour); Object.Destroy(beat); Object.Destroy(ouch);Object.Destroy(mist);
        foreach(var clip in airSounds.Values) Object.Destroy(clip);
        airSounds.Clear();physical=false;focus=Cases.NoId;
    }
}

internal sealed partial class FieldSession
{
    internal bool CarriedPatient(ulong id,out ulong target)
    {
        target=Cases.NoId;
        if(!loads.TryGetValue(id,out var load) || load.Arg!=0) return false;
        target=load.Peer;return true;
    }
}

internal sealed partial class Rig
{
    // Only the measured tank islands of the vanilla suit are detached.
    // Keep the original mesh intact for the rest of the animation pipeline.
    readonly Dictionary<Mesh,Mesh> cotSuits=new();
    SkinnedMeshRenderer? patientSkin;
    Mesh? originalSkin;

    void RestoreCotSuit()
    {
        if(patientSkin!=null && originalSkin!=null &&
            cotSuits.TryGetValue(originalSkin,out var replacement) && patientSkin.sharedMesh==replacement)
            patientSkin.sharedMesh=originalSkin;
        patientSkin=null;
        originalSkin=null;
    }

    void RemovePack(SkinnedMeshRenderer skin)
    {
        var source=skin.sharedMesh;
        if(source==null || PackVertices(source) is not bool[] pack || !source.isReadable) return;
        if(!cotSuits.TryGetValue(source,out var suit))
        {
            suit=Object.Instantiate(source);
            var keep=new List<int>();
            for(int i=0;i<source.subMeshCount;i++)
            {
                keep.Clear();
                var tris=source.GetTriangles(i);
                for(int n=0;n<tris.Length;n+=3)
                {
                    if(pack[tris[n]] || pack[tris[n+1]] || pack[tris[n+2]]) continue;
                    keep.Add(tris[n]);keep.Add(tris[n+1]);keep.Add(tris[n+2]);
                }
                suit.SetTriangles(keep,i,false);
            }
            cotSuits.Add(source,suit);
        }
        patientSkin=skin;
        originalSkin=source;
        skin.sharedMesh=suit;
    }

    internal void RestPatient(PlayerControllerB player)
    {
        var root=player.thisPlayerModel?.rootBone;
        if(root==null || root==player.transform) return;
        var neck=root.Find("spine.001/spine.002/spine.003/spine.004");
        var left=root.Find("thigh.L");
        var right=root.Find("thigh.R");
        if(neck==null || left==null || right==null) return;

        // Work from the animated spine and pelvis, so aiming, turning or an
        // interrupted crouch cannot roll the patient onto their stomach.
        var frame=MedicalCot.Frame;
        var spine=neck.position-root.position;
        var facing=Vector3.Cross(right.position-left.position,spine);
        if(spine.sqrMagnitude<.01f || facing.sqrMagnitude<.001f) return;
        var basis=Quaternion.LookRotation(facing,spine);
        var tilt=Quaternion.AngleAxis(-BedProfile.BackAngle,frame.forward);
        var recline=Quaternion.LookRotation(tilt*frame.up,tilt*(-frame.right));
        RemovePack(player.thisPlayerModel!);
        Save(root);
        root.SetPositionAndRotation(FieldSession.Bed-frame.right*.081f+frame.up*.199f,
            recline*Quaternion.Inverse(basis)*root.rotation);

        void Align(Transform bone,Transform child,Vector3 direction)
        {
            Save(bone);
            bone.rotation=Quaternion.FromToRotation(child.position-bone.position,direction)*bone.rotation;
        }
        void Leg(Transform thigh,string lower,string end)
        {
            var knee=thigh.Find(lower);
            var ankle=knee?.Find(end);
            if(knee==null || ankle==null) return;
            Align(thigh,knee,frame.right*(BedProfile.Knee-BedProfile.Seat)+frame.up*BedProfile.Rise);
            Align(knee,ankle,frame.right*.59f-frame.up*(BedProfile.FootDrop+.068f));
            var toe=ankle.Find(end=="foot.L"?"toe.L":"toe.R");
            if(toe!=null) Align(ankle,toe,frame.up+frame.right*.28f);
        }
        Leg(left,"shin.L","foot.L");
        Leg(right,"shin.R","foot.R");

        var animator=player.playerBodyAnimator;
        if(animator==null) return;
        if(!reach.TryGetValue(animator,out var chain)) reach[animator]=chain=ArmBones(player,animator);
        for(int i=0;i<6;i+=3)
        {
            if(chain[i]==null || chain[i+1]==null || chain[i+2]==null) continue;
            var side=frame.forward*(i==0?1:-1);
            Reach(chain[i]!,chain[i+1]!,chain[i+2]!,FieldSession.Bed+frame.up*.243f+side*.336f,
                side*.4f-frame.up);
        }
    }
    internal void Recoil(PlayerControllerB player,float age)
    {
        var root=player.thisPlayerModel?.rootBone;
        if(root==null || age>.34f) return;
        Save(root);root.position+=Vector3.up*(.045f*Mathf.Sin(age*Mathf.PI/.34f));
    }
    internal Vector3 Examine(PlayerControllerB actor,PlayerControllerB patient,Site site,float blend,bool first)
    {
        var root=actor.thisPlayerModel?.rootBone;
        var zone=Examination.Zone(site);
        var hit=Locations(patient)?[(int)site];
        var target=hit!=null?hit.position:patient.transform.position+Vector3.up*.3f;
        if(root==null) return target;
        float w=Mathf.SmoothStep(0,1,blend);
        Save(root);
        root.position+=Vector3.down*(.32f*w)+Vector3.ClampMagnitude(Vector3.ProjectOnPlane(target-root.position,Vector3.up),.22f)*w;
        var spine=root;
        for(int i=1;i<=4;i++)
        {
            spine=spine.Find("spine.00"+i);
            if(spine==null) break;
            Save(spine);
            spine.Rotate(actor.transform.right,(i==4?7:13)*w,Space.World);
            if(i==4 && zone==CheckZone.Chest) spine.Rotate(actor.transform.forward,32*w,Space.World);
        }
        var animator=actor.playerBodyAnimator;
        if(animator!=null && zone!=CheckZone.Chest)
        {
            if(!reach.TryGetValue(animator,out var arms)) reach[animator]=arms=ArmBones(actor,animator);
            for(int i=0;i<(zone==CheckZone.Mask?3:6);i+=3)
                if(arms[i]!=null && arms[i+1]!=null && arms[i+2]!=null)
                {
                    float sign=i==0?-1:1;
                    var aim=target+actor.transform.right*(sign*.11f)+Vector3.up*(.08f+.014f*Mathf.Sin(Time.time*11));
                    Reach(arms[i]!,arms[i+1]!,arms[i+2]!,Vector3.Lerp(arms[i+2]!.position,aim,w),actor.transform.right*sign-Vector3.up);
                }
        }
        if(first && !Native.Third && zone!=CheckZone.Chest)
        {
            Wipe(actor,true,w,target-actor.transform.right*.1f+Vector3.up*.08f);
            if(zone==CheckZone.Touch) Wipe(actor,false,w,target+actor.transform.right*.1f+Vector3.up*.08f);
        }
        if(first && actor.gameplayCamera!=null)
        {
            var cam=actor.gameplayCamera.transform;
            Save(cam);
            var delta=Vector3.ClampMagnitude(target+Vector3.up*(zone==CheckZone.Touch?.68f:.4f)-cam.position,.75f);
            delta.y=Mathf.Min(0,delta.y);
            if(!Physics.Linecast(cam.position,cam.position+delta,StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore))
                cam.position+=delta*w;
            cam.localRotation*=Quaternion.Euler(0,0,(zone==CheckZone.Chest?18:4)*w);
        }
        return target;
    }
    readonly Dictionary<Transform,Transform?[]> locations=new();
    static readonly string[] labels={"thigh.L","shin.L","foot.L","thigh.R","shin.R","foot.R",
        "arm.L_upper","arm.L_lower","hand.L","arm.R_upper","arm.R_lower","hand.R",
        "spine.004","spine.001","spine.004","spine.004","spine.004","spine.003","spine","spine.002"};
    Transform?[]? Locations(PlayerControllerB patient)
    {
        var root=patient.thisPlayerModel?.rootBone;
        if(root==null) return null;
        if(locations.TryGetValue(root,out var result)) return result;
        result=new Transform?[labels.Length];
        foreach(var bone in root.GetComponentsInChildren<Transform>())
            for(int i=0;i<labels.Length;i++) if(labels[i]==bone.name) result[i]=bone;
        return locations[root]=result;
    }

    // Sample after collapse and transport IK, before moving the examiner's camera.
    internal ulong SelectSite(PlayerControllerB owner,FieldSession link,out Site site)
    {
        var camera=owner.gameplayCamera.transform;
        ulong target=Cases.NoId;
        site=Site.None;
        float best=.24f;
        foreach(var p in StartOfRound.Instance.allPlayerScripts)
        {
            if(p==null || p==owner || p.isPlayerDead || !p.isPlayerControlled ||
                (!link.Eligible(p.actualClientId) && TraumaState.Covered((byte)(link.Pose(p.actualClientId)>>56))==0) || Vector3.Distance(owner.transform.position,p.transform.position)>2.2f ||
                !World.WithinReach(owner.actualClientId,p.actualClientId)) continue;
            var bones=Locations(p);
            if(bones==null) continue;
            for(int i=0;i<bones.Length;i++)
            {
                if(bones[i]==null || i<12 && (link.Missing(p.actualClientId)&TraumaState.Flag((Limb)(i/3)))!=0) continue;
                var delta=bones[i]!.position-camera.position;
                if(Vector3.Dot(camera.forward,delta)<=0) continue;
                float miss=Vector3.Cross(camera.forward,delta).magnitude;
                if(miss>=best) continue;
                best=miss;target=p.actualClientId;site=i==12?Site.Head:(Site)i;
            }
        }
        return target;
    }

    internal void Handle(PlayerControllerB carrier,PlayerControllerB patient,PlayerControllerB? other)
    {
        var anim=carrier.playerBodyAnimator;
        if(anim==null || carrier.thisPlayerModel==null || carrier.isClimbingLadder || carrier.inVehicleAnimation) return;
        var centre=other==null?patient.transform.position:(carrier.transform.position+other.transform.position)*.5f;
        var axis=Vector3.ProjectOnPlane(carrier.transform.position-centre,Vector3.up).normalized;
        var end=centre+axis*.99f+Vector3.up*(other==null?.48f:.86f);
        if(!reach.TryGetValue(anim,out var arms)) reach[anim]=arms=ArmBones(carrier,anim);
        for(int i=0;i<=3;i+=3)
        {
            var side=carrier.transform.right*(i==0?-1:1);
            if(arms[i]!=null && arms[i+1]!=null && arms[i+2]!=null)
                Reach(arms[i]!,arms[i+1]!,arms[i+2]!,end+side*.35f,side-Vector3.up);
        }
    }
}
