using System;

namespace LethalTrauma;

internal enum Limb { LeftLeg, RightLeg, LeftArm, RightArm, Head }
internal enum Condition { Healthy, Broken, Splinted, Missing }
[Flags]
internal enum Impact { None = 0, Fall = 1, Blow = 2, Wound = 4 }
internal enum Care { None, Bandage, Leg, Arm, Ship, Wake, LeftLeg, RightLeg, LeftArm, RightArm, Oxygen, Relief, Pressure, Tank, Transfusion, Epinephrine, Prosthetic, Bionic }

// Pure game rules. A single instance belongs to the local player for one outing.
internal sealed partial class TraumaState
{
    internal static int Grip(Report state) => (state & Report.LostArms) switch
    {
        Report.LostArms => -1,
        Report.LostRightArm => 0,
        _ => 1
    };
    internal static bool ShowProp(bool pocketed,bool held,bool current) =>
        !pocketed && (!held || current);
    internal static float Support(float floor,float lowest) =>
        Math.Clamp(floor+.003f-lowest,-1.15f,.6f);

    private readonly Condition[] limbs = new Condition[5];
    private float bleedingTimer,cutAge;
    internal Report Regional {get;private set;}
    float concussion;
    internal float BreathCost=>1f+(Details[Site.Neck]>=Lesion.Fracture?.38f:Details[Site.Neck]!=0?.22f:0)+((Regional&Report.Ribs)!=0?.16f:0)+((Regional&Report.Lung)!=0?.38f:0);
    internal void Injure(Report flags)
    {
        flags&=RegionalInjuries.Mask;
        if(flags==0 || Terminal) return;
        Regional|=flags;
        if((flags&Report.Concussion)!=0) Details.Record(Site.Head,Lesion.Bruise);
        if((flags&Report.Pelvis)!=0) Details.Record(Site.Pelvis,Lesion.Fracture);
        if((flags&Report.Ribs)!=0) Details.Record(Site.Chest,Lesion.Fracture);
        if((flags&Report.Lung)!=0) Details.Record(Site.Lung,Lesion.Fracture);
        if((flags&Report.Concussion)!=0) concussion=45;
        Pain=Math.Max(Pain,.4f);
        Cancel();
    }
    private bool fainted;
    public float Blood {get; private set;}=1;
    public float Pain {get; private set;}
    internal float ReliefSeconds {get;private set;}
    public float FeltPain=>Life.Stimulated?0:Pain*(1-.55f*Life.Adrenaline)*(ReliefSeconds>0?.25f:1);
    internal Care Focus;
    internal Report Exam;
    internal int Reading;
    internal string Subject="";
    internal int ExamHealth;
    internal string ExamKey="";
    internal Condition Display(Limb limb)
    {
        if(Subject=="") return this[limb];
        return (Exam&Flag(limb))!=0?Condition.Missing:(Exam&FractureBit(limb))!=0?Condition.Broken:
            (Exam&SupportBit(limb))!=0?Condition.Splinted:Condition.Healthy;
    }
    internal static readonly Care[] Choices={Care.None,Care.Bandage,Care.LeftArm,Care.RightArm,
        Care.LeftLeg,Care.RightLeg,Care.Wake,Care.Oxygen,Care.Relief};
    internal void SelectArea(int step)
    {
        Focus=Choices[(Array.IndexOf(Choices,Focus)+step+Choices.Length)%Choices.Length];
        Cancel();
    }
    internal static Report FractureBit(Limb limb)=>(Report)(1<<(14+(int)limb));
    internal static Report SupportBit(Limb limb)=>(Report)(1<<(18+(int)limb));
    internal static bool Specific(Care c)=>c>=Care.LeftLeg && c<=Care.RightArm;
    internal static Limb Area(Care c)=>(Limb)(c-Care.LeftLeg);
    internal static Report Need(Care c)=>Specific(c)?FractureBit(Area(c)):c switch
    {
        Care.Leg=>Report.Leg, Care.Arm=>Report.Arm, Care.Bandage or Care.Pressure=>Report.Blood, Care.Tank or Care.Transfusion or Care.Epinephrine or Care.Prosthetic or Care.Bionic=>Report.Active,
        Care.Ship=>Report.Ship|Report.Injured, Care.Wake=>Report.Down,
        Care.Oxygen=>Report.LowAir, Care.Relief=>Report.Hurting, _=>Report.None
    };
    internal const int DoseMask=3<<30;
    internal static int DoseStage(int reading)=>(int)((uint)reading>>30);
    internal static string Warning(int reading)=>DoseStage(reading) switch
    {
        3 when (reading&255)==0=>"CARDIAC ARREST / SHIP COT",
        3=>"CRITICAL EPINEPHRINE OD",
        2=>"EPINEPHRINE / CARDIAC STRAIN",
        1=>"EPINEPHRINE ACTIVE",
        _=>""
    };
    internal const int ReserveBit=1<<29;
    internal bool Reserve {get;private set;}
    internal static bool Indicated(Care care,Report report,int reading)
    {
        var required=Need(care);
        if(required==0 || (report&(Report.Active|Report.Head))!=Report.Active ||
           (report&required)!=required) return false;
        if((care==Care.Wake || care==Care.Epinephrine) && DoseStage(reading)==3 && (reading&255)==0) return false;
        if(care==Care.Epinephrine) return reading!=0;
        if(care==Care.Transfusion) return reading!=0 && ((reading>>8)&127)<100;
        if(care==Care.Tank) return reading!=0 && (reading&ReserveBit)==0;
        return true;
    }

    internal bool UseReserve()
    {
        if(!Reserve || (Life.LungAir>.2f && Life.SpO2>.84f)) return false;
        Reserve=false;
        Life.Oxygen();
        return true;
    }

    internal static Care Exact(Care c,Report state)
    {
        if(c!=Care.Leg && c!=Care.Arm) return c;
        var left=c==Care.Leg?Care.LeftLeg:Care.LeftArm;
        return (state&Need(left))!=0?left:left+1;
    }
    internal Care Choose(Report state,bool ship,bool other)
    {
        if((state&(Report.Active|Report.Head))!=Report.Active) return Care.None;
        if(Focus==Care.None) return Kit.Choose(state,ship,other);
        if((state&Need(Focus))==0) return Care.None;
        if(Focus==Care.Wake) return other?Focus:Care.None;

        return Kit.Find(MedicalKit.Required(Focus))>=0?Focus:Care.None;
    }
    internal static float TimeFor(Care c,Report state,bool self)=>
        Seconds(c)*(self && c!=Care.Ship && (state&Report.LostArms)!=0?1.5f:1);
    internal static bool Hands(Report state,Care c)=>c==Care.Ship || (state&Report.LostArms)!=Report.LostArms;
    internal int Monitor=>(int)Math.Round(Life.Pulse) | ((int)Math.Round(Blood*100)<<8) |
        ((int)Math.Round(FeltPain*100)<<15) | ((int)Math.Round(Life.SpO2*100)<<22) | (Reserve?ReserveBit:0) | (Life.Toxicity<<30);
    public float Shock=>Math.Min(1,Math.Max(0,.84f-Blood)*2+.22f*FeltPain);
    internal static float Roll(Report state)
    {
        var legs=state&Report.LostLegs;
        if(legs==Report.LostLeftLeg) return (state&Report.LostLeftArm)!=0?-18:-10;
        if(legs==Report.LostRightLeg) return (state&Report.LostRightArm)!=0?18:10;
        return 0;
    }
    private float elapsed;
    public Condition this[Limb limb] => limbs[(int)limb];
    public int Bleeding { get; private set; }
    // 0 healthy, 1 bruise, 2 fracture, 3 bleeding, 4 stabilized, 5 absent, 6 stump, 7 fitted.
    internal byte Segment(int i)
    {
        Site site=i<12?(Site)i:i==12?Site.Abdomen:i==13?Site.Chest:Site.Head;
        Limb limb=i<12?(Limb)(i/3):Limb.Head;
        if(i<12 && this[limb]==Condition.Missing)
        {
            if(Fitted(limb)!=Prosthesis.None) return 7;
            return i%3!=0?(byte)5:(OpenStumps&(1<<(int)limb))!=0?(byte)6:(byte)8;
        }
        int mask=1<<(int)site;
        if(i==12) mask|=1<<(int)Site.Pelvis;
        if(i==13) mask|=1<<(int)Site.Lung;
        if(i==14) mask|=(1<<(int)Site.Neck)|(1<<(int)Site.Eye)|(1<<(int)Site.Ear);
        if(Bleeding>0 && ((mask&(1<<(int)Wound))!=0 || Wound==Site.None && i==13)) return 3;
        if((Dressings&mask)!=0 || i<12 && this[limb]==Condition.Splinted) return 4;
        if(i<12 && this[limb]==Condition.Broken || i==12 && (Regional&Report.Pelvis)!=0 ||
           i==13 && (Regional&(Report.Ribs|Report.Lung|Report.Internal))!=0 || Details[site]>=Lesion.Hairline) return 2;
        return Details[site]!=0 || i==14 && (Regional&Report.Concussion)!=0 || i==13 && Pain>.1f && !Details.Any?(byte)1:(byte)0;
    }

    internal string HudStatus(string notice)
    {
        if(Treatment!=Care.None) return "TREATING";
        if(Bleeding>0 || (Regional&Report.Internal)!=0) return "BLEEDING";
        if((Regional&Report.Concussion)!=0) return "CONCUSSION";
        if(this[Limb.LeftLeg]==Condition.Broken || this[Limb.RightLeg]==Condition.Broken)
            return Crawling?"FRACTURE / CRAWL":"FRACTURE / WALK ONLY";
        if(this[Limb.LeftArm]==Condition.Broken || this[Limb.RightArm]==Condition.Broken) return "ARM FRACTURE";
        if(Life.Holding) return "HOLDING BREATH";
        return notice.Length<=36?notice:notice.Substring(0,35)+"…";
    }
    internal Site Wound=Site.None;
    internal int Dressings,Compression;
    internal bool SelfCare=>Treatment!=Care.None && !helping;
    void Dress(Site aimed,bool pressure)
    {
        var site=Wound!=Site.None?Wound:aimed!=Site.None?aimed:Site.Chest;
        int bit=1<<(int)site;
        Dressings|=bit;
        if(pressure) Compression|=bit;
    }
    private static readonly MedicalKit NoCase = new(Cases.NoId);
    public MedicalKit Kit { get; private set; } = NoCase;

    public void Equip(MedicalKit? kit)
    {
        if (ReferenceEquals(Kit, kit ?? NoCase)) return;
        Cancel();
        Kit = kit ?? NoCase;
    }
    public readonly Vitals Life = new();
    public Care Treatment { get; private set; }
    internal static float ReviveSeconds=2.5f;
    internal float BloodLossMultiplier=1, StretcherSpeed=1;
    public static float Seconds(Care action) => action == Care.Ship ? 6f :
        action == Care.Epinephrine ? 1.25f : action == Care.Pressure ? 3f : action == Care.Transfusion ? 5f :
        action == Care.Bandage ? 2f : action == Care.Wake ? ReviveSeconds : 4f;
    private bool helping;
    public float Duration => TimeFor(Treatment,State(),!helping)*(Treatment==Care.Ship?1:UseTime)/
        (Treatment==Care.Ship?1:1-GripPenalty);
    public float Progress => elapsed / Duration;
    public int Legs => Hurt(Limb.LeftLeg) + Hurt(Limb.RightLeg);
    public int Arms => Hurt(Limb.LeftArm) + Hurt(Limb.RightArm);
    public bool Injured => Details.Any || Regional!=0 || Bleeding != 0 || Legs != 0 || Arms != 0;
    internal Rescue Transport;
    internal bool OnCot, Tactical;
    public bool Carried, Carrying, HoldingPart;
    public bool Spring;
    public bool Terminal => this[Limb.Head] == Condition.Missing;
    public float HeadTime { get; private set; }
    public bool Immobile => OnCot || Web>0 || Life.Collapse>0 || Life.Down || Carried || Terminal;
    public bool Occupied => Carrying || HoldingPart;
    public int LostArms => Unsupported(Limb.LeftArm) + Unsupported(Limb.RightArm);
    public int LostLegs => Unsupported(Limb.LeftLeg) + Unsupported(Limb.RightLeg);
    internal bool Prone;
    public bool Crawling => Prone || LostLegs > 0;
    public bool CanRun => !Crawling && !Immobile && !Carrying && (Life.Stimulated || ((Regional&Report.Pelvis)==0 && Legs==0));
    public bool Utility => LostArms < 2;
    public int Slots(int count) => Utility ? Math.Max(0, count - SlotPenalty) : 0;
    public int Lost(Limb limb) => this[limb] == Condition.Missing ? 1 : 0;
    internal static Report Flag(Limb limb) => (Report)(256 << (int)limb);

    public bool Sever(Limb limb, float seconds = 6f)
    {
        if (Terminal || (uint)limb >= limbs.Length || Lost(limb) != 0) return false;
        Cancel();
        attacker=null;
        Details.Remove(limb);
        limbs[(int)limb] = Condition.Missing;
        if(LostLegs>0) Prone=false;
        if (limb == Limb.Head)
        {
            Life.Wake();
            HeadTime = seconds;
        }
        else {
            Life.Missing=Amputations;
            int removed=7<<(3*(int)limb);
            Dressings&=~removed; Compression&=~removed;
            OpenStumps|=1<<(int)limb;
            Wound=limb<=Limb.RightLeg?Site.Pelvis:Site.Chest;
            cutAge=0; Bleeding = 2; Pain=1; bleedingTimer = 0; }
        return true;
    }

    public bool Countdown(float dt)
    {
        if (!Terminal) return false;
        HeadTime = Math.Max(0, HeadTime - Math.Max(0, dt));
        return HeadTime <= 0;
    }

    public Limb? PickLoss(bool leg, bool left)
    {
        for (int i = 0; i < 4; i++)
        {
            Limb l = (Limb)(((leg ? 0 : 2) + (left ? 0 : 1)) ^ i);
            if (Lost(l) == 0) return l;
        }
        return null;
    }
    private int Hurt(Limb limb) => this[limb] == Condition.Healthy || Fitted(limb)!=Prosthesis.None ? 0 : 1;
    private bool IsBroken(Limb limb) => this[limb] == Condition.Broken;
    private bool NeedsSplint(Limb first, Limb second) => IsBroken(first) || IsBroken(second);
    private bool Fixed(Limb a, Limb b) => this[a] == Condition.Splinted || this[b] == Condition.Splinted;

    public float Speed=>BasicLeg && !Crawling ? Math.Min(.75f,WalkingSpeed) : WalkingSpeed;
    private float WalkingSpeed=>Life.Stimulated && !Immobile && !Crawling && !Occupied?1f:BaseSpeed*GaitScale*((Regional&Report.Pelvis)!=0 && !Crawling?.52f:1f)*(1-.35f*Math.Max(0,Shock-.25f)-.2f*Life.Recovery);
    internal readonly CrawlMotor Motor=new();
    private float CrawlSpeed()
    {
        if(LostLegs+LostArms==4) return .026f;
        float SupportOf(Limb side)=>Fitted(side)!=Prosthesis.None?1:this[side] switch
        {
            Condition.Missing=>0, Condition.Broken=>.35f, Condition.Splinted=>.75f, _=>1
        };
        float hands=SupportOf(Limb.LeftArm)+SupportOf(Limb.RightArm);
        float legs=SupportOf(Limb.LeftLeg)+SupportOf(Limb.RightLeg);
        float stride=legs<=1?.11f+.07f*legs:.18f+.12f*(legs-1);
        float pull=hands<=1?.4f+.35f*hands:.75f+.25f*(hands-1);
        return stride*pull;
    }

    private float BaseSpeed
    {
        get
        {
            if (Immobile) return 0f;
            if (Crawling) return CrawlSpeed();
            if (Carrying) return Transport==Rescue.Stretcher?(Tactical?.93f:.78f)*StretcherSpeed:Transport==Rescue.Litter?.43f:Transport==Rescue.Drag?.39f:.58f;
            bool supported = Fixed(Limb.LeftLeg, Limb.RightLeg);
            if (Legs == 2 && !NeedsSplint(Limb.LeftLeg, Limb.RightLeg)) return 0.55f;
            if (Legs == 2) return supported ? 0.35f : 0.18f;
            if (Legs == 1) return supported ? 0.70f : 0.40f;
            return 1f;
        }
    }

    // Existing pocketed items stay in place. Never resize or reorder the game's slots.
    public int Capacity => BasicArms==0?HandCapacity:Math.Min(HandCapacity,Slots(4));
    private int HandCapacity => LostArms == 2 ? 0 :
        LostArms == 1 ? (Arms == 1 ? 2 : Fixed(Limb.LeftArm,Limb.RightArm) ? 1 : 0) :
        Arms == 0 ? int.MaxValue : Arms == 1 ?
        (Fixed(Limb.LeftArm, Limb.RightArm) ? 3 : 2) :
        (!NeedsSplint(Limb.LeftArm, Limb.RightArm) ? 2 : Fixed(Limb.LeftArm, Limb.RightArm) ? 1 : 0);
    public bool CanHold(bool twoHanded) => Capacity > 0 && (!twoHanded || (Arms == 0 && GripPenalty==0));
    public bool CanPickUp(int usedSlots, bool twoHanded) => !Immobile && !Occupied && CanHold(twoHanded) && usedSlots < Capacity;

    public void Reset()
    {
        Web=WebGrace=StrikeGrace=Escape=0; Survived=0;
        Prosthetics=0;
        Motor.Reset();
        Array.Clear(limbs, 0, limbs.Length);
        Prone=false;
        Spring = false;
        HeadTime = 0;
        Transport=Rescue.None;
        OnCot=Tactical=Carrying = Carried = HoldingPart = false;
        Heal();
        Equip(null);
        Reserve=false; Focus=Care.None; Subject=""; Exam=0; Reading=0; ReliefSeconds=0; Blood=1; Pain=0; fainted=false;
        Life.Reset();
    }

    private string? attacker;
    private float since;
    private int accumulated;
    internal int Consecutive(string source,int loss,float now)
    {
        if(source!=attacker || now-since>6f || now<since)
        {
            attacker=source;
            since=now;
            accumulated=0;
        }
        if(source is not ("BaboonBirdAI" or "HoarderBugAI" or "ButlerEnemyAI" or "BushWolfEnemy" or
            "PumaAI" or "CadaverBloomAI" or "GiantKiwiAI" or "BlobAI")) return loss;
        accumulated+=loss;
        return accumulated;
    }

    private void Heal()
    {
        Dressings=Compression=0;
        Details=default; Ring=Blur=0;
        Regional=0;
        concussion=0;
        attacker=null;
        for (int i = 0; i < limbs.Length; i++)
            if (limbs[i] != Condition.Missing) limbs[i] = Condition.Healthy;
        StopBleeding();
        Cancel();
    }

    public void Cancel()
    {
        elapsed = 0;
        Treatment = Care.None;
    }

    private void StopBleeding()
    {
        OpenStumps=0;
        Wound=Site.None;
        Bleeding = 0;
        bleedingTimer = 0;
    }

    private Limb? Fracture(Limb left, Limb right, bool leftFirst)
    {
        var limb = leftFirst ? left : right;
        if (this[limb] != Condition.Healthy) limb = leftFirst ? right : left;
        if (this[limb] != Condition.Healthy) return null;
        limbs[(int)limb] = Condition.Broken;
        return limb;
    }

    // Only confirmed, non-lethal health loss is passed in. One fracture per hit at most.
    public Limb? Hit(Impact kind, int loss, bool leftFirst, int legThreshold, int armThreshold, int bleedThreshold)
    {
        if (loss <= 0) return null;
        Pain=Math.Min(1,Pain+loss/75f);
        Cancel();
        if ((kind & Impact.Wound) != 0 && bleedThreshold > 0 && loss >= bleedThreshold)
        {
            Wound=Site.None;
            Bleeding = loss >= 2 * bleedThreshold || Bleeding > 0 ? 2 : 1;
            bleedingTimer=0;
        }
        if ((kind & Impact.Fall) != 0 && loss >= legThreshold)
            return Fracture(Limb.LeftLeg, Limb.RightLeg, leftFirst);
        if ((kind & Impact.Blow) != 0 && loss >= armThreshold)
            return Fracture(Limb.LeftArm, Limb.RightArm, leftFirst);
        return null;
    }

    public bool Circulate(float dt,bool running)
    {
        if(dt<=0 || Terminal) return false;
        ReliefSeconds=Math.Max(0,ReliefSeconds-dt);
        if(Ring>0 && (Ring=Math.Max(0,Ring-dt))==0) Details[Site.Ear]=0;
        if(Blur>0 && (Blur=Math.Max(0,Blur-dt))==0) Details[Site.Eye]=0;
        Pain=Math.Max(0,Pain-dt*.009f);
        if(concussion>0 && (concussion=Math.Max(0,concussion-dt))==0) {Regional&=~Report.Concussion; Details[Site.Head]=0;}
        bool internalLoss=(Regional&Report.Internal)!=0;
        if(internalLoss) Blood=Math.Max(0,Blood-dt*.003f*BloodLossMultiplier);
        if(Bleeding==0 && !internalLoss) Blood=Math.Min(1,Blood+dt*.002f);
        if(Bleeding!=0)
        {
            if(Bleeding==2 && Amputations>0)
            {
                Blood=Math.Max(0,Blood-dt*BloodLossMultiplier*SeverRules.Drain(Amputations,cutAge+dt*.5f));
                cutAge+=dt;
            }
            float open=Bleeding==1?Math.Min(dt,60-bleedingTimer):dt;
            Blood=Math.Max(0,Blood-open*BloodLossMultiplier*(Bleeding==1?.0035f:.0085f)*(running && CanRun?1.5f:1));
            bleedingTimer+=dt;
            if(Bleeding==1 && bleedingTimer>=60) StopBleeding();
        }
        if(Details[Site.Abdomen]!=0 && running && CanRun) Pain=Math.Min(1,Pain+dt*.022f);
        if(Blood>.60f) fainted=false;
        float drain=internalLoss?.003f:0;
        // Project at rest. Buckling ends sprint, so sprint rate would toggle the lock.
        if(Bleeding>0) drain+=Bleeding==1?.0035f:.0085f;
        if(Bleeding==2) drain+=SeverRules.Drain(Amputations,cutAge);
        Life.Circulation(Blood,drain*BloodLossMultiplier,fainted || Blood<=.45f);
        if(Life.Stimulated || Blood>.45f || fainted) return false;
        fainted=true;
        return true;
    }

    public Report State(bool ship = false)
    {
        var r = Report.Active;
        if(Prone) r|=Report.Prone;
        if(Regional!=0 || Details.Any) r|=Regional|Report.Injured;
        if(Life.LungAir<=.6f || Life.SpO2<.94f) r|=Report.LowAir;
        if(Pain>.05f && ReliefSeconds<=0) r|=Report.Hurting;
        if(Treatment!=Care.None) r|=Report.Treating;
        if(Bleeding==2) r|=Report.Heavy;
        for(int i=0;i<4;i++)
        {
            if(limbs[i]==Condition.Broken) r|=FractureBit((Limb)i);
            if(limbs[i]==Condition.Splinted) r|=SupportBit((Limb)i);
        }
        if (Life.EyesClosed) r |= Report.Eyes;
        if (Life.Down) r |= Report.Down;
        if (Bleeding > 0) r |= Report.Blood;
        if (NeedsSplint(Limb.LeftLeg, Limb.RightLeg)) r |= Report.Leg;
        if (NeedsSplint(Limb.LeftArm, Limb.RightArm)) r |= Report.Arm;
        if (Bleeding > 0 || Legs > LostLegs || Arms > LostArms) r |= Report.Injured;
        for (int i = 0; i < limbs.Length; i++)
            if (Unsupported((Limb)i)!=0) r |= Flag((Limb)i);
        if(Prosthetics!=0) r|=Report.Injured;
        if (Terminal) r |= Report.Eyes | (Spring ? Report.Spring : Report.None);
        if (ship) r |= Report.Ship;
        return r;
    }

    public Care NextCare(bool onShip) => Choose(State(onShip), onShip, false);

    public bool Advance(Care action, float seconds,bool other=false)
    {
        if (action != Treatment || helping!=other) Cancel();
        helping=other;
        if(!Hands(State(),action)) {Cancel();return false;}
        if (action == Care.None || Immobile || Occupied) return false;
        Treatment = action;
        elapsed += Math.Max(0, seconds);
        if (elapsed < Duration) return false;
        Cancel();
        return true;
    }

    public void ApplyCare(Care action,Site aimed=Site.None)
    {
        if(Bleeding>0 && (action==Care.Bandage || action==Care.Pressure)) Dress(aimed,action==Care.Pressure);
        if(Specific(action))
        {
            var area=Area(action);
            if(IsBroken(area)) limbs[(int)area]=Condition.Splinted;
            return;
        }
        switch (action)
        {
            case Care.Oxygen: Life.Oxygen(true); break;
            case Care.Relief: ReliefSeconds=45; break;
            case Care.Ship: Heal(); break;
            case Care.Wake: Life.Wake(); break;
            case Care.Tank: Reserve=true; break;
            case Care.Prosthetic:
            case Care.Bionic:
                if(CanFit(State(),SocketStatus,aimed))
                    Fit((Limb)((int)aimed/3),action==Care.Bionic?Prosthesis.Bionic:Prosthesis.Basic);
                break;
            case Care.Epinephrine: Life.Inject(); break;
            case Care.Transfusion: Blood=Math.Min(1,Blood+.35f); break;
            case Care.Bandage when Bleeding==2:
                Bleeding=1;
                bleedingTimer=0;
                break;
            case Care.Pressure:
            case Care.Bandage: StopBleeding(); break;
            case Care.Leg:
            case Care.Arm:
                var limb = action == Care.Leg ? Limb.LeftLeg : Limb.LeftArm;
                if (!IsBroken(limb)) limb = action == Care.Leg ? Limb.RightLeg : Limb.RightArm;
                if (IsBroken(limb)) limbs[(int)limb] = Condition.Splinted;
                break;
        }
    }
}
