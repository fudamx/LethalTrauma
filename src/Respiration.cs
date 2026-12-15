using System;

namespace LethalTrauma;

internal enum Breath { Inhale, Deep, Exhale, Pant, Panic, Gasp, Cough, Choke, Hold, Release }

// Four bits each for sound and effort, one byte for the chest target.
internal static class BreathEvent
{
    internal static int Pack(Breath kind,float effort,float volume)=>
        (int)kind | ((int)Math.Round(Math.Clamp(effort,0,1)*15)<<4) |
        ((int)Math.Round(Math.Clamp(volume,0,1)*255)<<8);
    internal static Breath Kind(int data)=>(Breath)(data&15);
    internal static float Force(int data)=>((data>>4)&15)/15f;
    internal static float Volume(int data)=>((data>>8)&255)/255f;
    internal static bool Valid(int data)=>(uint)data<=65535 && Kind(data)<=Breath.Release;
}

internal sealed partial class Vitals
{
    const float Step=.01f;
    internal float LungAir {get;private set;}=1;
    internal float SpO2 {get;private set;}=1;
    internal float CO2 {get;private set;}
    internal bool Holding {get;private set;}
    internal float Tension=>Holding?Unit(.15f+CO2*.85f):0;
    internal float Chest {get;private set;}
    internal Breath Rhythm {get;private set;}
    internal Action<int>? RespiratoryEvent;
    internal float Load;
    internal bool Irritant,Aspiration;
    internal bool OxygenActive=>Sealed || oxygenSeconds>0;
    float oxygenSeconds,phase,force,cadence,irritation,rescue;
    double remainder;
    bool pending,ignoreHeld,expired;
    int sequence;

    void ResetRespiration()
    {
        LungAir=SpO2=1;
        CO2=oxygenSeconds=phase=force=cadence=irritation=rescue=Load=Chest=0;
        remainder=0;
        sequence=0;
        Holding=pending=ignoreHeld=expired=Irritant=Aspiration=false;
        Rhythm=Breath.Inhale;
    }

    void Emit(Breath sound,float effort)=>
        RespiratoryEvent?.Invoke(BreathEvent.Pack(sound,effort,LungAir));

    void Cough(Breath sound)
    {
        GaspStarted=true;
        Gasp=1;
        gaspCooldown=1.35f;
        phase=0;
        if(sound!=Breath.Choke) breathCooldown=.28f;
        LungAir=Math.Max(0,LungAir-.055f);
        exhale=.52f;
        force=1;
        Rhythm=sound;
        Emit(sound,1);
    }

    void Inhale(Breath kind,float amount,float effort)
    {
        startTilt=HeadTilt;
        recoil=1;
        Rhythm=kind;
        Shallow=kind==Breath.Inhale || kind==Breath.Panic || kind==Breath.Pant;
        LungAir=Unit(LungAir+amount);
        CO2=Unit(CO2-(Shallow?.26f:.9f));
        if(kind==Breath.Deep) Pulse=Math.Max(72,Pulse-12);
        Relief=Shallow?.45f:1;
        Gasp=kind==Breath.Gasp?1:0;
        GaspStarted|=kind==Breath.Gasp;
        if(kind!=Breath.Panic && kind!=Breath.Pant)
        {
            emptySeconds=0;
            expired=false;
            if(SpO2<.75f) rescue=gaspCooldown=1.35f;
        }
        force=effort;
        phase=Shallow?.14f:.42f;
        exhale=0;
        breathCooldown=Shallow?.36f:.78f;
        Emit(kind,effort);
    }

    bool RespiratoryTick(float dt,bool press,bool key,bool run,bool water,bool auto,
        float seconds,int fractures,int bleeding)
    {
        if(Sealed) water=false;
        pending|=press;
        remainder+=dt;
        bool breathed=false;
        while(remainder>=.0099999 && !Down)
        {
            remainder-=.01;
            drySeconds=Math.Max(0,drySeconds-Step);
            oxygenSeconds=Math.Max(0,oxygenSeconds-Step);
            breathCooldown=Math.Max(0,breathCooldown-Step);
            gaspCooldown=Math.Max(0,gaspCooldown-Step);
            cadence=Math.Max(0,cadence-Step);
            rescue=Math.Max(0,rescue-Step);
            exhale=Math.Max(0,exhale-Step);
            if(water || drySeconds>0) Fog=0;
            if(water)
            {
                // Vanilla owns the drowning deadline. Never draw air underwater.
                if(Holding) Emit(Breath.Release,0);
                Holding=pending=false;
                held=exhale=phase=0;
                SpO2=Unit(SpO2+Step*(OxygenActive?.18f:-.06f*(1-LungAir)));
                continue;
            }

            bool tap=pending && !key;
            if(!key) ignoreHeld=false;
            if(key && pending && !ignoreHeld && !Holding)
            {
                Holding=true;
                phase=exhale=held=0;
                Emit(Breath.Hold,0);
            }
            pending=false;
            bool release=Holding && !key;
            bool deep=release && held>=.5499f;
            if(release) { Holding=false; tap=true; }
            if(Holding) held+=Step;

            float work=AirMultiplier*(run?1.8f:1)*(1+.12f*bleeding+.48f*ShockFade+.35f*Load);
            float demand=work/Math.Max(1,seconds);
            float effort=Unit((Pulse-80)/95+.4f*Debt+(run?.28f:0)+.6f*Load);
            float used=Step*demand*(OxygenActive?.45f:1);
            if(Sealed && !Holding)
            {
                CO2=Unit(CO2-Step*.6f);
                LungAir=Unit(LungAir+Step*.35f);
                used=0;
            }
            // Sealed lungs retain their volume, but rising CO2 displaces available oxygen.
            CO2=Unit(CO2+used*(Holding?1.35f:.74f));
            float available=LungAir*(1-.82f*CO2);
            float diffusion=OxygenActive?.28f:Math.Min(.23f,available*.54f);
            SpO2=Unit(SpO2+Step*diffusion-used*.82f);
            if(!Holding)
            {
                LungAir=Math.Max(0,LungAir-used);
                if(LungAir<.00002f) LungAir=0;
            }

            if(Holding && (CO2>=.999f || SpO2<.75f || held>=16))
            {
                Holding=false;
                ignoreHeld=true;
                Inhale(Breath.Gasp,.52f,1);
                gaspCooldown=1.35f;
                breathed=true;
            }
            else if(!Holding)
            {
                if(phase>0 && (phase-=Step)<=0)
                {
                    exhale=.4f+.32f*force;
                    Emit(Breath.Exhale,force);
                }
                bool critical=SpO2<.75f;
                bool panic=Fear>.64f || ShockFade>.64f || fractures>=3;
                bool pant=Debt>.46f || Load>.62f || (run && effort>.55f);
                irritation=(!Sealed && Irritant) || Aspiration?irritation+Step:0;
                if(tap && breathCooldown<=0)
                {
                    Inhale(deep?Breath.Deep:Breath.Inhale,deep?.79f:.24f,deep?.72f:.34f);
                    breathed=true;
                }
                else if(gaspCooldown<=0 && (tap || critical || irritation>=(Irritant?.4f:2.4f)))
                {
                    irritation=0;
                    Cough(critical || Aspiration?Breath.Choke:Breath.Cough);
                }
                else if(tap) Emit(Breath.Release,0);
                else if(Sealed && cadence<=0 && breathCooldown<=0)
                {
                    cadence=run?1.4f:3;
                    Inhale(Breath.Inhale,.2f,.68f);
                    breathed=true;
                }
                else if(breathCooldown<=0 && auto && LungAir<=.48f)
                {
                    Inhale(Breath.Deep,.78f,.55f);
                    breathed=true;
                }
                else if((panic || pant) && cadence<=0 && breathCooldown<=0 && LungAir<.88f)
                {
                    // A repeating pair of short and staggered inspirations, independent of frame rate.
                    cadence=panic?(++sequence%3==0?1.63f:sequence%3==1?.55f:1.04f):1.24f-.46f*effort;
                    Inhale(panic?Breath.Panic:Breath.Pant,panic?.068f:.12f,Math.Max(.74f,effort));
                    breathed=true;
                }

                if(LungAir>0 && (!critical || rescue>0)) { expired=false; emptySeconds=0; }
                else if(LungAir==0 || critical)
                {
                    if(expired) emptySeconds+=Step;
                    expired=true;
                    if(emptySeconds>=GraceSeconds-.0001f) KnockOut(Blackout.Air,0,fractures,bleeding);
                }
            }

            float outflow=Holding?0:Unit(exhale*5);
            // Heat and moisture are deposited only during expiration.
            float mist=outflow*Unit(.65f*force+.42f*effort+.43f);
            if(drySeconds<=0) Fog=Unit(Fog+Step*(mist-Fog)*(mist>Fog?5:.85f));
            float lift=phase>0?force:0;
            float target=.62f*(LungAir-.55f)+lift-.34f*outflow*force;
            if(!Holding) Chest+=(target-Chest)*Step*(phase>0?15:6);
        }
        if(Down) remainder=0;
        return breathed;
    }
}
