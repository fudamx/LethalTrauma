using System;

namespace LethalTrauma;

internal enum Limb { LeftLeg, RightLeg, LeftArm, RightArm, Head }
internal enum Condition { Healthy, Broken, Splinted, Missing }
[Flags]
internal enum Impact { None = 0, Fall = 1, Blow = 2, Wound = 4 }
internal enum Care { None, Bandage, Leg, Arm, Ship, Wake }

// Pure game rules. A single instance belongs to the local player for one outing.
internal sealed class TraumaState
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
    private float bleedingTimer;
    private int pulsesLeft;
    private float elapsed;
    public Condition this[Limb limb] => limbs[(int)limb];
    public int Bleeding { get; private set; }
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
    public static float Seconds(Care action) => action == Care.Ship ? 6f :
        action == Care.Bandage ? 2f : action == Care.Wake ? 2.5f : 4f;
    public float Duration => Seconds(Treatment);
    public float Progress => elapsed / Duration;
    public int Legs => Hurt(Limb.LeftLeg) + Hurt(Limb.RightLeg);
    public int Arms => Hurt(Limb.LeftArm) + Hurt(Limb.RightArm);
    public bool Injured => Bleeding != 0 || Legs != 0 || Arms != 0;
    public bool Carried, Carrying, HoldingPart;
    public bool Spring;
    public bool Terminal => this[Limb.Head] == Condition.Missing;
    public float HeadTime { get; private set; }
    public bool Immobile => Life.Down || Carried || Terminal;
    public bool Occupied => Carrying || HoldingPart;
    public int LostArms => Lost(Limb.LeftArm) + Lost(Limb.RightArm);
    public int LostLegs => Lost(Limb.LeftLeg) + Lost(Limb.RightLeg);
    public bool Crawling => LostLegs > 0;
    public bool CanRun => !Immobile && Legs == 0 && !Carrying;
    public bool Utility => LostArms < 2;
    public int Slots(int count) => Utility ? Math.Max(0, count - LostArms * 2) : 0;
    public int Lost(Limb limb) => this[limb] == Condition.Missing ? 1 : 0;
    internal static Report Flag(Limb limb) => (Report)(256 << (int)limb);

    public bool Sever(Limb limb, float seconds = 6f)
    {
        if (Terminal || (uint)limb >= limbs.Length || Lost(limb) != 0) return false;
        Cancel();
        attacker=null;
        limbs[(int)limb] = Condition.Missing;
        if (limb == Limb.Head)
        {
            Life.Wake();
            HeadTime = seconds;
        }
        else {
            Life.Missing=LostLegs+LostArms;
            Bleeding = 2; pulsesLeft = 12; bleedingTimer = 0; }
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
    private int Hurt(Limb limb) => this[limb] == Condition.Healthy ? 0 : 1;
    private bool IsBroken(Limb limb) => this[limb] == Condition.Broken;
    private bool NeedsSplint(Limb first, Limb second) => IsBroken(first) || IsBroken(second);
    private bool Fixed(Limb a, Limb b) => this[a] == Condition.Splinted || this[b] == Condition.Splinted;

    public float Speed
    {
        get
        {
            if (Immobile) return 0f;
            if (Crawling) return (LostLegs == 2 ? .11f : .18f) * (LostArms == 2 ? .4f : LostArms == 1 ? .75f : 1f);
            if (Carrying) return .58f;
            bool supported = Fixed(Limb.LeftLeg, Limb.RightLeg);
            if (Legs == 2 && !NeedsSplint(Limb.LeftLeg, Limb.RightLeg)) return 0.55f;
            if (Legs == 2) return supported ? 0.35f : 0.18f;
            if (Legs == 1) return supported ? 0.70f : 0.40f;
            return 1f;
        }
    }

    // Existing pocketed items stay in place. Never resize or reorder the game's slots.
    public int Capacity => LostArms == 2 ? 0 :
        LostArms == 1 ? (Arms == 1 ? 2 : Fixed(Limb.LeftArm,Limb.RightArm) ? 1 : 0) :
        Arms == 0 ? int.MaxValue : Arms == 1 ?
        (Fixed(Limb.LeftArm, Limb.RightArm) ? 3 : 2) :
        (!NeedsSplint(Limb.LeftArm, Limb.RightArm) ? 2 : Fixed(Limb.LeftArm, Limb.RightArm) ? 1 : 0);
    public bool CanHold(bool twoHanded) => Capacity > 0 && (!twoHanded || Arms == 0);
    public bool CanPickUp(int usedSlots, bool twoHanded) => !Immobile && !Occupied && CanHold(twoHanded) && usedSlots < Capacity;

    public void Reset()
    {
        Array.Clear(limbs, 0, limbs.Length);
        Spring = false;
        HeadTime = 0;
        Carrying = Carried = HoldingPart = false;
        Heal();
        Equip(null);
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
        Bleeding = pulsesLeft = 0;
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
        Cancel();
        if ((kind & Impact.Wound) != 0 && bleedThreshold > 0 && loss >= bleedThreshold)
        {
            Bleeding = loss >= 2 * bleedThreshold || Bleeding > 0 ? 2 : 1;
            pulsesLeft = 12;
        }
        if ((kind & Impact.Fall) != 0 && loss >= legThreshold)
            return Fracture(Limb.LeftLeg, Limb.RightLeg, leftFirst);
        if ((kind & Impact.Blow) != 0 && loss >= armThreshold)
            return Fracture(Limb.LeftArm, Limb.RightArm, leftFirst);
        return null;
    }

    public int Bleed(float seconds, bool sprinting, int health)
    {
        if (Bleeding == 0 || seconds <= 0) return 0;
        bleedingTimer += seconds * (sprinting && CanRun ? 1.5f : 1f);
        int amount = 0;
        while (bleedingTimer >= 5f && pulsesLeft > 0)
        {
            bleedingTimer -= 5f;
            amount += Bleeding;
            if (--pulsesLeft == 0) StopBleeding();
        }
        return Math.Min(amount, Math.Max(0, health - 10));
    }

    public Report State(bool ship = false)
    {
        var r = Report.Active;
        if (Life.EyesClosed) r |= Report.Eyes;
        if (Life.Down) r |= Report.Down;
        if (Bleeding > 0) r |= Report.Blood;
        if (NeedsSplint(Limb.LeftLeg, Limb.RightLeg)) r |= Report.Leg;
        if (NeedsSplint(Limb.LeftArm, Limb.RightArm)) r |= Report.Arm;
        if (Bleeding > 0 || Legs > LostLegs || Arms > LostArms) r |= Report.Injured;
        for (int i = 0; i < limbs.Length; i++)
            if (limbs[i] == Condition.Missing) r |= Flag((Limb)i);
        if (Terminal) r |= Report.Eyes | (Spring ? Report.Spring : Report.None);
        if (ship) r |= Report.Ship;
        return r;
    }

    public Care NextCare(bool onShip) => Kit.Choose(State(onShip), onShip, false);

    public bool Advance(Care action, float seconds)
    {
        if (action != Treatment) Cancel();
        if (action == Care.None || Immobile || Occupied) return false;
        Treatment = action;
        elapsed += Math.Max(0, seconds);
        if (elapsed < Duration) return false;
        Cancel();
        return true;
    }

    public void ApplyCare(Care action)
    {
        switch (action)
        {
            case Care.Ship: Heal(); break;
            case Care.Wake: Life.Wake(); break;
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
