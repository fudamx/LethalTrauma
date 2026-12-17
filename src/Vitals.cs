using System;

namespace LethalTrauma;

internal enum StressStage : byte { Calm, Nervous, Afraid, Terrified, Panic }
internal enum Blackout { None, Air, Bleeding, Fall, Hit, Blast, Shock, Cardiac }
[Flags]
internal enum Report { None=0, Blood=1, Leg=2, Arm=4, Down=8, Eyes=16, Active=32, Injured=64, Ship=128,
    LostLeftLeg=256, LostRightLeg=512, LostLeftArm=1024, LostRightArm=2048, Head=4096,
    LostLegs=LostLeftLeg | LostRightLeg, LostArms=LostLeftArm | LostRightArm, Loss=LostLegs | LostArms,
    Spring=8192, BrokenLL=1<<14, BrokenRL=1<<15, BrokenLA=1<<16, BrokenRA=1<<17,
    // Bits 18..21 mirror the four fracture bits for splints.
    LowAir=1<<22, Hurting=1<<23, Treating=1<<24, Heavy=1<<25, Prone=1<<26, Concussion=1<<27, Ribs=1<<28, Lung=1<<29,
    Pelvis=1<<30, Internal=1<<31, All=-1 }

internal sealed partial class Vitals
{
    internal static bool Nearby(float squared)=>squared>=0 && squared<=225;
    internal float BaseBlackout=18f,ExtraBlackout=3f;
    internal int Missing;
    internal float Fear,Adrenaline,Light;
    internal float Recovery,Debt;
    internal float Pressure, Muffling;
    internal float StressLevel=>100*Pressure;
    internal StressStage Stage=>Classify(Pressure);
    static StressStage Classify(float value)=>value switch
    {
        <.20f=>StressStage.Calm, <.45f=>StressStage.Nervous, <.70f=>StressStage.Afraid,
        <.88f=>StressStage.Terrified, _=>StressStage.Panic
    };
    internal void Fright(float amount)=>Pressure=Unit(Pressure+amount);
    internal float Surroundings(float dt,float dark,float danger,bool alone,float injury,float fear=0,bool ship=false)
    {
        float goal=ship?0:Unit((alone?.61f*dark:0)+danger*(alone?1:.8f)+injury*.23f+.24f*Unit(fear));
        float rate=goal>Pressure?.085f+.45f*danger:ship?.75f:alone?.055f:.52f;
        Pressure+=(goal-Pressure)*(1-(float)Math.Exp(-rate*Math.Max(0,dt)));
        return Pressure;
    }
    internal float Pulse=72;
    internal string PulseText=>$"Pulse {(int)Math.Round(Pulse)} BPM";
    internal float AirMultiplier=>1f+.32f*Debt+Math.Max(0,Pulse-90f)/95f;
    internal void Stress(float seconds,float fear,float brightness,bool sprint,float effort=0,float injury=0)
    {
        float Step(float value,float target,float rate)=>value+(target-value)*(1f-(float)Math.Exp(-rate*seconds));
        Fear=Math.Max(0,Math.Min(1,fear));
        Light=Math.Max(0,Math.Min(1,brightness));
        Debt=Step(Debt,sprint?1:0,sprint?.32f:.16f);
        float bpm=Classify(Fear) switch
        {
            StressStage.Calm=>0, StressStage.Nervous=>12, StressStage.Afraid=>34,
            StressStage.Terrified=>58, _=>88
        };
        Muffling=Step(Muffling,Stage==StressStage.Panic?.68f:0,4);
        if(Muffling<.001f) Muffling=0;
        Adrenaline=Step(Adrenaline,bpm/88,Fear>Adrenaline?1.5f:.13f);
        float target=Math.Min(195f,72f+88f*Adrenaline+(sprint?48:0)+effort+injury+Math.Max(0,.3f-Air)*80f);
        Pulse=Step(Pulse,target,target>Pulse?.85f:.26f);
        UpdatePulse();
    }
    internal float Fog {get;private set;}
    float drySeconds,exhale;
    internal float DrySeconds=>drySeconds;
    internal void WipeGlass()
    {

        drySeconds=2;
    }
    internal bool Sealed;
    internal float Strain=>Unit(Math.Max(Adrenaline,Math.Max(Panic,(Pulse-110)/80)));
    float duration=BlinkSeconds, reflexCooldown, doubleTime;
    bool flash;
    internal void Flash()=>flash=true;
    internal float Diplopia=>Down?0:Unit((4-doubleTime)*6)*Unit(doubleTime/2);
    internal void HeadImpact(int damage,bool blast,bool fall,bool bluntHead)
    {
        if(!(blast && damage>0 || fall && damage>=25 || bluntHead && damage>=20)) return;
        doubleTime=4;
        ImpactMark(damage);
    }
    internal void RepairGlass()=>Scuffs=0;
    internal float Scuffs {get;private set;}
    internal void ImpactMark(int damage)
    {
        if(damage>=20) Scuffs=Math.Min(1,Scuffs+damage*.009f);
    }
    internal (bool hold,int air,bool closed,int pulse,string inhale,string blink,string hint)
        HudKey(string inhale,string blink,string hint) =>
        (Holding,AirSegments,EyesClosed,(int)Math.Round(Pulse),inhale,blink,hint);
    int AirSegments=>Math.Max(0,Math.Min(8,(int)Math.Ceiling(Air*8)));
    internal string AirGauge
    {
        get
        {
            int n=AirSegments;
            return "["+new string('|',n)+new string('.',8-n)+"]";
        }
    }
    internal string EyeCue=>EyesClosed?"Closed":"Ready";
    internal string Precision=>$"Air {Air:P0}   SpO2 {SpO2:P0}   Eyes {EyeCue}   {(int)Math.Round(Pulse)} BPM";
    public float Air => LungAir;
    public float TimeLeft { get; private set; }
    public Blackout Cause { get; private set; }
    internal float BlackoutProgress;
    internal float Darkness => BlackoutProgress*BlackoutProgress*(3-2*BlackoutProgress);
    public bool Down => TimeLeft > 0;
    private float closed, emptySeconds;
    private float recoil,startTilt;
    public float HeadTilt => Math.Max(Hypoxia,startTilt*recoil*recoil*(3f-2f*recoil));
    public const float GraceSeconds=8f;
    public float Hypoxia => Math.Min(1f,emptySeconds/GraceSeconds);
    private float bloodDeadline=float.PositiveInfinity;
    internal float ShockFade { get; private set; }
    internal float Panic=>Math.Max(Math.Max(.32f*Unit(1-Air/.28f),Hypoxia),Unit((.92f-SpO2)*3));
    internal float Distress=>Math.Max(ShockFade,Panic);
    internal float Gasp { get; private set; }
    internal bool GaspStarted { get; private set; }
    internal bool Shallow { get; private set; }
    internal float Relief { get; private set; }
    static float Unit(float value)=>Math.Clamp(value,0,1);
    float Remaining=>Math.Min(bloodDeadline,GraceSeconds-emptySeconds);
    internal float Collapse=>Down || Stimulated?0:Unit((1.45f-Remaining)/.85f);
    internal float Struggle
    {
        get
        {
            if(Down) return 1;
            float t=Unit((4.5f-Remaining)/4.5f);
            float Retreat(float at)=>Unit((t-at)*40)*Unit(1-(t-at)*5);
            return Unit(t-.24f*Retreat(.25f)-.32f*Retreat(.54f)-.28f*Retreat(.77f)-Relief*.14f);
        }
    }
    internal float Tunnel(float beat)
    {
        float cold=ShockFade*(.66f+.21f*beat);
        float air=.18f*Unit(1-Air/.28f)+.09f*(float)Math.Floor(emptySeconds);
        return Unit(Math.Max(cold,air)+.18f*Gasp-.14f*Relief);
    }
    internal void Circulation(float blood,float drain,bool fainted)
    {
        ShockFade=Unit((.77f-blood)/.32f);
        bloodDeadline=fainted || drain<=0?float.PositiveInfinity:Math.Max(0,blood-.45f)/drain;
    }
    public bool EyesClosed => closed > 0 || Down;
    public float Lid
    {
        get
        {
            if(Down) return 1;
            float t=Math.Clamp(Math.Min(closed/(duration*.34f),(duration-closed)/(duration*.2f)),0,1);
            return t*t*(3-2*t);
        }
    }
    public const float BlinkSeconds = .115f;

    public void Reset()
    {
        ResetResponse(); flash=Sealed=false; reflexCooldown=doubleTime=0;
        BlackoutProgress=drySeconds=exhale=Fog=Scuffs=Muffling=Pressure=Recovery=Debt=Fear=Adrenaline=Light=0; Pulse=72; Missing=0;
        Circulation(1,0,false);
        ResetRespiration();
        Gasp=Relief=0;
        GaspStarted=Shallow=false;
        recoil=startTilt=emptySeconds = closed = TimeLeft = 0;
        Cause = Blackout.None;
    }

    public void KnockOut(Blackout cause, int damage, int fractures, int bleeding)
    {
        if(Arrest) return;
        if(Stimulated && (cause==Blackout.Air || cause==Blackout.Bleeding))
        { if(cause==Blackout.Air) DeferAir=true; return; }
        float duration=BaseBlackout+ExtraBlackout*Math.Max(0,Math.Min(4,Missing));
        if(cause==Blackout.Bleeding) duration+=5f;
        if(Down && duration<TimeLeft) return;
        TimeLeft=duration;
        InterruptBreath();
        Cause = cause;
        closed = 0;
    }

    internal void Oxygen(bool mask=false)
    {
        Gasp=CO2=0; Relief=1;
        LungAir=1;
        SpO2=Math.Max(SpO2,.94f);
        oxygenSeconds=mask?8:4;
        InterruptBreath();
        startTilt=HeadTilt;
        recoil=1;
        emptySeconds=0;
    }

    public void SyncWater(float remaining) => LungAir = Math.Max(0,Math.Min(Air,remaining));

    public void Wake()
    {
        if(Arrest) return;
        Gasp=Relief=0;
        GaspStarted=Shallow=false;
        recoil=startTilt=emptySeconds = TimeLeft = closed = 0;
        Recovery=Cause==Blackout.None?0:1;
        reflexCooldown=2;
        LungAir = Math.Max(.7f, Air);
        SpO2=Math.Max(.94f,SpO2); CO2=0;
        InterruptBreath();
        Cause = Blackout.None;
    }

    // Timers use scaled game seconds.
    public bool Tick(float dt, bool inhale, bool blink, bool running, bool submerged,
        float airSeconds, int fractures, int bleeding, bool holding=false)
    {
        if (!float.IsFinite(dt) || dt<=0f) return false;
        GaspStarted=false;
        Gasp=Math.Max(0,Gasp-dt*3);
        Relief=Math.Max(0,Relief-dt*1.6f);
        BlackoutProgress=GlassRules.BlackoutStep(BlackoutProgress,Down,dt);
        ResponseStep(dt,fractures,bleeding);
        Recovery=Math.Max(0,Recovery-dt/3);
        doubleTime=Math.Max(0,doubleTime-dt);
        if (Down)
        {
            RespiratoryTick(Math.Min(dt,TimeLeft),false,false,false,submerged,airSeconds,fractures,bleeding);
            if(Arrest) return false;
            TimeLeft -= dt;
            if (TimeLeft <= 0) Wake();
            return false;
        }
        recoil=Math.Max(0,recoil-dt/.68f);
        closed = Math.Max(0, closed - dt);
        reflexCooldown=Math.Max(0,reflexCooldown-dt);
        bool exhausted=Debt>=.9f || ShockFade>=.7f;
        bool reflex=flash || (exhausted && reflexCooldown<=0);
        flash=false;
        if(closed<=0 && (blink || reflex))
        {
            duration=blink?BlinkSeconds:exhausted?.24f:.14f;
            closed=duration;
            reflexCooldown=6;
        }
        return RespiratoryTick(dt,inhale,holding,running,submerged,airSeconds,fractures,bleeding);
    }
}

internal enum Supply { Empty, Bandage, Splint, Oxygen, Relief, Monitor, Pressure, Tank, Scanner, BloodBag, Stretcher, Epinephrine, Prosthetic, Bionic }

internal sealed class MedicalKit
{
    public const int Size = 4;
    private readonly Supply[] slots = new Supply[Size];
    public int Selected { get; private set; }
    public Supply this[int index] => index >= 0 && index < Size ? slots[index] : Supply.Empty;

    public readonly ulong Id;
    public bool Available => Id != Cases.NoId;
    public MedicalKit(ulong id)
    {
        Id = id;
    }
    internal static bool Instant(Supply item)=>item==Supply.Monitor || item==Supply.Scanner || item==Supply.Stretcher;
    public static bool Accepts(Supply value)=>value>=Supply.Bandage && value<=Supply.Bionic;
    public static string Name(Supply value)=>value switch
    {
        Supply.Bandage=>"Sterile Bandage", Supply.Pressure=>"Pressure Bandage",
        Supply.Oxygen=>"Oxygen Mask", Supply.Relief=>"Painkillers", Supply.Monitor=>"Pulse Oximeter",
        Supply.Prosthetic=>"Basic Mechanical Prosthetic", Supply.Bionic=>"Bionic Hydraulic Prosthetic",
        Supply.Epinephrine=>"Epinephrine Auto-Injector", Supply.Tank=>"Oxygen Tank", Supply.Scanner=>"Medical Scanner", Supply.BloodBag=>"Blood Bag",
        _=>value.ToString()
    };
    public static int Price(Supply value)=>value switch
    {
        Supply.Bandage=>8, Supply.Splint=>14, Supply.Oxygen=>20, Supply.Relief=>12, Supply.Monitor=>30,
        Supply.Pressure=>16, Supply.Tank=>35, Supply.Scanner=>120, Supply.BloodBag=>50, Supply.Prosthetic=>40, Supply.Bionic=>110, Supply.Epinephrine=>45, Supply.Stretcher=>75, _=>60
    };
    public static int BasePounds(Supply value)=>value switch
    {
        Supply.Bandage=>2, Supply.Splint=>4, Supply.Oxygen=>6, Supply.Relief=>1, Supply.Monitor=>2,
        Supply.Pressure=>3, Supply.Tank=>15, Supply.Scanner=>6, Supply.BloodBag=>3, Supply.Prosthetic=>6, Supply.Bionic=>4, Supply.Epinephrine=>1, Supply.Stretcher=>18, _=>0
    };
    public float Pounds
    {
        get { int total=0; foreach(var item in slots) total+=BasePounds(item); return total*.5f; }
    }

    public void Select(int slot)
    {
        if (Available && slot >= 0 && slot < Size) Selected = slot;
    }

    public bool Move(int from, int to)
    {
        if (!Available || from == to || to < 0 || to >= Size || !Accepts(this[from])) return false;
        (slots[from], slots[to]) = (slots[to], slots[from]);
        return true;
    }

    public int Count(Supply kind)
    {
        int n = 0;
        foreach (var item in slots) if (item == kind) n++;
        return n;
    }

    public void Cycle() => Select((Selected + 1) % Size);
    public int Find(Supply kind)
    {
        for (int i = 0; i < Size; i++)
        {
            int index = (Selected + i) % Size;
            if (slots[index] == kind) return index;
        }
        return -1;
    }

    public bool Replace(int slot, Supply expected, Supply next)
    {
        if (!Available || slot < 0 || slot >= Size || slots[slot] != expected ||
            (next != Supply.Empty && !Accepts(next))) return false;
        slots[slot] = next;
        return true;
    }

    // Preserve all v0.28 cargo codes. Only kits containing a new item use four-bit cells.
    const int Extended=1<<16;
    public int Pack()
    {
        int bits=3;
        foreach(var item in slots) if(item>Supply.Monitor) bits=4;
        int packed=bits==4?Extended:0;
        for(int i=0;i<Size;i++) packed|=(int)slots[i]<<(bits*i);
        return packed;
    }

    internal static bool ValidPack(int packed)
    {
        bool extended=(packed&Extended)!=0;
        int bits=extended?4:3;
        if(packed<0 || packed>=(extended?Extended*2:4096)) return false;
        int limit=(int)(extended?Supply.Bionic:Supply.Monitor);
        for(int i=0;i<Size;i++) if(((packed>>(bits*i))&((1<<bits)-1))>limit) return false;
        return true;
    }

    public void Load(int packed)
    {
        if(!Available || !ValidPack(packed)) return;
        int bits=(packed&Extended)!=0?4:3;
        for(int i=0;i<Size;i++) slots[i]=(Supply)((packed>>(bits*i))&((1<<bits)-1));
    }

    public static Supply Required(Care care) => care switch
    {
        Care.Pressure=>Supply.Pressure, Care.Tank=>Supply.Tank, Care.Transfusion=>Supply.BloodBag, Care.Epinephrine=>Supply.Epinephrine,
        Care.Prosthetic=>Supply.Prosthetic, Care.Bionic=>Supply.Bionic,
        Care.Oxygen=>Supply.Oxygen, Care.Relief=>Supply.Relief, Care.Bandage => Supply.Bandage, Care.Leg or Care.Arm or Care.LeftLeg or Care.RightLeg or Care.LeftArm or Care.RightArm => Supply.Splint, _ => Supply.Empty
    };

    public Care Choose(Report patient, bool onShip, bool other)
    {
        if ((patient & (Report.Active | Report.Head)) != Report.Active) return Care.None;
        if (!other && onShip && (patient & Report.Injured) != 0) return Care.Ship;
        if((patient&Report.Blood)!=0 && Find(Supply.Pressure)>=0 &&
            ((patient&Report.Heavy)!=0 || Find(Supply.Bandage)<0)) return Care.Pressure;
        bool bandage = (patient & Report.Blood) != 0 && Find(Supply.Bandage) >= 0;
        if (other && (patient & Report.Down) != 0) return bandage ? Care.Bandage : Care.Wake;
        bool canSplint = Find(Supply.Splint) >= 0;
        if (bandage && this[Selected] != Supply.Splint) return Care.Bandage;
        if (canSplint && (patient & Report.Leg) != 0) return Care.Leg;
        if (canSplint && (patient & Report.Arm) != 0) return Care.Arm;
        return bandage ? Care.Bandage : Care.None;
    }
}

internal sealed class EyeAdaptation
{
    // Reject one anomalous GPU readback, not one rendered frame.
    float previous,older;
    bool primed;
    internal float Sample(float light)
    {
        if(!primed) { previous=older=light; primed=true; }
        float median=Math.Clamp(light,Math.Min(previous,older),Math.Max(previous,older));
        older=previous; previous=light;
        return median;
    }
    internal float EV {get;private set;}
    internal float Glare {get;private set;}
    internal bool Flash {get;private set;}
    float filtered=.35f, dwell, elapsed, cooldown;
    bool dark;

    // Meter displayed brightness directly. The entry and exit bands are
    // farther apart than the maximum gain of this effect.
    internal static float Meter(float[] samples)
    {
        Array.Sort(samples);
        float sum=0;
        for(int i=8;i<40;i++) sum+=samples[i];
        return sum/32;
    }

    internal void Update(float dt,float light,bool active,float glareScale=1,bool torch=false)
    {
        Flash=false;
        if(!active)
        {
            EV=Glare=dwell=elapsed=cooldown=0;
            filtered=.35f;dark=false;primed=false;return;
        }
        if(float.IsNaN(light) || float.IsInfinity(light)) return;
        dt=Math.Clamp(dt,0,.1f);
        filtered+=((torch?Math.Max(.64f,light):Math.Clamp(light,0,1))-filtered)*(1-(float)Math.Exp(-dt*4));
        cooldown=Math.Max(0,cooldown-dt);
        bool changing=dark?filtered>.26f:filtered<.075f && cooldown<=0;
        dwell=changing?dwell+dt:0;
        if(!dark && dwell>=.5f)
        {
            dark=true;elapsed=dwell=0;
        }
        else if(dark && dwell>=.24f)
        {
            // Only sustained darkness followed by strong light produces glare.
            Glare=Math.Clamp(glareScale,0,1)*Math.Clamp((elapsed-2)/3,0,1)*Math.Clamp((filtered-.32f)/.3f,0,1);
            Flash=Glare>=.4f;
            dark=false;dwell=0;cooldown=2.5f;
        }
        float target=0;
        if(dark)
        {
            elapsed+=dt;
            float t=Math.Clamp((elapsed-.45f)/5.5f,0,1);
            target=.9f*t*t*(3-2*t);
        }
        else
        {
            target=-.42f*Glare;
            Glare*= (float)Math.Exp(-dt*1.35f);
        }
        float step=(target-EV)*(1-(float)Math.Exp(-dt*(Glare>.5f?8:3)));
        EV=Math.Clamp(EV+Math.Clamp(step,-dt*1.25f,dt*1.6f),-.42f,.9f);
        if(!dark && EV<.0001f && EV>-.0001f && target<.0001f) EV=0;
    }
}
