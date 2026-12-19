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
    internal bool Holding=>Rhythm==Breath.Hold;
    internal const float FillSeconds=1.6f, RestHoldSeconds=20, SprintHoldSeconds=10;
    internal bool Inhaling=>Rhythm==Breath.Inhale;
    internal float Tension=>Holding?.15f+.85f*(float)holdProgress:0;
    internal static float ExhaleSeconds(float amount)=>.1f+Unit(amount);
    internal float Chest {get;private set;}
    internal Breath Rhythm {get;private set;}=Breath.Release;
    internal Action<int>? RespiratoryEvent;
    internal float Load;
    internal bool Irritant,Aspiration;
    internal bool OxygenActive=>Sealed || oxygenSeconds>0;
    float oxygenSeconds,force,irritation,inhaled,reflexDelay,reflexInhale;
    double remainder,holdProgress;
    internal bool AutoBreathing;
    bool automatic;
    float nextBreath;
    bool ignoreHeld,expired;

    float fillTime=FillSeconds;
    // Measure both inclusive windows in the same 10 ms ticks as gas exchange.
    int cycleTicks,holdTicks;
    bool previousBreath;
    int pattern;
    float CarbonRate=>Stage>=StressStage.Terrified?1.35f:1;

    void ResetRespiration()
    {
        LungAir=SpO2=1;
        CO2=oxygenSeconds=force=irritation=inhaled=reflexDelay=reflexInhale=Load=Chest=0;
        remainder=holdProgress=0;
        previousBreath=automatic=false;
        nextBreath=0;
        pattern=0;
        cycleTicks=holdTicks=0;
        Obstructed=false; Haunt=Glitch=0;
        fillTime=FillSeconds;
        ignoreHeld=expired=Irritant=Aspiration=false;
        Rhythm=Breath.Release;
    }

    void Emit(Breath sound,float effort)
    {
        Rhythm=sound;
        RespiratoryEvent?.Invoke(BreathEvent.Pack(sound,effort,LungAir));
    }

    void InterruptBreath()
    {
        if(Inhaling || Holding || reflexInhale>0 || exhale>0) Emit(Breath.Release,0);
        holdProgress=0;
        inhaled=exhale=reflexDelay=reflexInhale=0;
    }

    void Cough(Breath sound)
    {
        GaspStarted=true;
        Gasp=1;
        reflexDelay=1.35f;
        LungAir=Math.Max(0,LungAir-.055f);
        exhale=.52f;
        force=1;
        Emit(sound,1);
    }

    void BeginInhale()
    {
        holdTicks=0;
        fillTime=FillSeconds*(Stage==StressStage.Panic
            ? ((pattern++ & 3) switch {0=>.55f,1=>.81f,2=>.64f,_=>.74f})
            : Stage>=StressStage.Afraid?.84f:1);
        startTilt=HeadTilt;
        recoil=1;
        Gasp=inhaled=exhale=reflexInhale=0;
        Shallow=true;
        force=.72f;
        Emit(Breath.Inhale,force);
        if(LungAir>=1) BeginHold();
    }

    void Fill()
    {
        inhaled+=Step;
        LungAir=Unit(LungAir+Step/fillTime);
        CO2=Unit(CO2-Step);
        SpO2=Unit(SpO2+Step*.35f);
        emptySeconds=0;
        expired=false;
        if(SpO2<.75f) reflexDelay=1.35f;
        Shallow=inhaled<.55f;
        Relief=Shallow?.45f:1;
        if(!automatic && LungAir>=.99999f) BeginHold();
    }

    void BeginHold()
    {
        LungAir=1;
        holdProgress=0;
        Emit(Breath.Hold,0);
    }

    void Exhale(float amount,bool exerted=false)
    {
        // The effort nibble carries the inhalation duration, excluding the hold.
        force=Math.Max(1/15f,Unit(amount));
        exhale=ExhaleSeconds(force);
        Fog=Math.Max(Fog,(Stage>=StressStage.Afraid?.45f:.32f)+.4f*force);
        CO2=Unit(CO2-.6f*force);
        if(Stage==StressStage.Panic) Emit(Breath.Panic,Math.Max(.85f,force));
        else Emit(exerted && force>=.8f?Breath.Pant:Breath.Exhale,force);
    }

    void Reflex(bool unconscious)
    {
        force=unconscious?.52f:1;
        LungAir=Unit(LungAir+(unconscious?.26f:.055f));
        CO2=Unit(CO2-(unconscious?.38f:.08f));
        reflexDelay=unconscious?3:1.35f;
        reflexInhale=unconscious?.42f:.28f;
        if(!unconscious) { GaspStarted=true; Gasp=1; }
        Emit(unconscious?Breath.Deep:Breath.Gasp,force);
    }

    bool RespiratoryTick(float dt,bool press,bool key,bool run,bool water,
        float seconds,int fractures,int bleeding)
    {
        water=water && !Sealed;
        if(!key) ignoreHeld=false;
        if(water || Obstructed || Down || !AutoBreathing || press || key)
        {
            automatic=false;
            nextBreath=.35f;
        }
        if(water || Obstructed)
        {
            InterruptBreath();
            Fog=0;
        }
        // Handle both edges immediately, even between two gas exchange steps.
        bool started=press && !Down && !Obstructed && !water && !ignoreHeld && !Inhaling && !Holding;
        if(started) BeginInhale();
        if(!automatic && !key && (Inhaling || Holding))
        {
            if(Inhaling && inhaled==0) Fill();
            // Only deliberate manual cycles count. Tapping at full air and reflexes never calm.
            bool paced=Holding && inhaled>=.06f && holdTicks<=(Haunt>0?16:Stage==StressStage.Panic?28:120);
            if(paced && previousBreath && cycleTicks>=250 && cycleTicks<=700)
                Pressure=Unit(Pressure-.14f);
            previousBreath=paced;
            cycleTicks=0;
            Exhale(inhaled/fillTime,run && Pulse>=140 && !Sealed);
        }

        remainder+=dt;
        // Allow for rounding when a float frame delta ends on a step boundary.
        while(remainder>=.01-2e-6)
        {
            remainder-=.01;
            if(cycleTicks<=700) cycleTicks++;
            drySeconds=Math.Max(0,drySeconds-Step);
            oxygenSeconds=Math.Max(0,oxygenSeconds-Step);
            reflexDelay=Math.Max(0,reflexDelay-Step);
            exhale=Math.Max(0,exhale-Step);

            if(Obstructed)
            {
                LungAir=Unit(LungAir-Step*.16f);
                SpO2=Unit(SpO2-Step*.065f);
                CO2=Unit(CO2+Step*.12f);
                if(!Down && SpO2<.45f)
                {
                    if(Stimulated) { DeferAir=true; continue; }
                    KnockOut(Blackout.Air,0,fractures,bleeding);
                    remainder=0;
                    break;
                }
                continue;
            }
            if(water)
            {
                // Vanilla owns the drowning deadline. Never draw air underwater.
                SpO2=Unit(SpO2+Step*(OxygenActive?.18f:-.06f*(1-LungAir)));
                continue;
            }

            float effort=Unit((Pulse-80)/95+.4f*Debt+(run?.28f:0)+.6f*Load);
            if(AutoBreathing && !Down && !key && !ignoreHeld && !Inhaling && !Holding &&
               reflexDelay<=0 && reflexInhale<=0 && exhale<=0 && SpO2>=.75f)
            {
                nextBreath-=Step;
                if((nextBreath<=0 && LungAir<.92f) || LungAir<.48f)
                {
                    automatic=true;
                    previousBreath=false;
                    BeginInhale();
                    fillTime=1.6f-.85f*effort;
                }
            }
            if(Inhaling)
            {
                Fill();
                if(automatic && LungAir>=.99999f)
                {
                    LungAir=1;
                    automatic=false;
                    float strain=Unit(effort+(run?.28f:0)+.09f*fractures+.13f*bleeding);
                    nextBreath=2.7f-2.45f*strain;
                    Exhale(.42f+.52f*strain,run);
                }
            }
            else if(Holding)
            {
                // Each second spends a fraction of the same budget, even across sprint changes.
                double cost=.01/(run?SprintHoldSeconds:RestHoldSeconds);
                holdTicks++;
                holdProgress+=cost;
                CO2=Unit(CO2+(float)cost*CarbonRate);
                if(holdProgress>=1-1e-9)
                {
                    ignoreHeld=true;
                    CO2=Unit(CO2-.6f);
                    Cough(Breath.Cough);
                }
            }
            else
            {
                float work=AirMultiplier*(run?1.8f:1)*(1+.12f*bleeding+.48f*ShockFade+.35f*Load);
                float used=Step*AirBurn*work/Math.Max(1,seconds)*(OxygenActive?.45f:1);
                CO2=Unit(CO2+used*.74f*CarbonRate);
                float available=LungAir*(1-.82f*CO2);
                float diffusion=OxygenActive?.28f:Math.Min(.23f,available*.54f);
                SpO2=Unit(SpO2+Step*diffusion-used*.82f);
                LungAir=Math.Max(0,LungAir-used);
                if(LungAir<.00002f) LungAir=0;

                if(reflexInhale>0 && (reflexInhale-=Step)<=0) Exhale(force);
                bool critical=SpO2<.75f;
                irritation=(!Sealed && Irritant) || Aspiration?irritation+Step:0;
                if(reflexDelay<=0 && exhale<=0)
                {
                    if(Down || critical) Reflex(Down);
                    else if(irritation>=(Irritant?.4f:2.4f))
                    {
                        irritation=0;
                        Cough(Aspiration?Breath.Choke:Breath.Cough);
                    }
                }

                // Reflex gasps alone cannot reset the hypoxia deadline.
                if(!Down)
                {
                    if(LungAir>0 && (!critical || (reflexDelay>0 && !expired))) { expired=false; emptySeconds=0; }
                    else
                    {
                        if(expired) emptySeconds+=Step;
                        expired=true;
                        if(emptySeconds>=GraceSeconds-.0001f)
                        {
                            if(Stimulated) { DeferAir=true; continue; }
                            KnockOut(Blackout.Air,0,fractures,bleeding);
                            remainder=0;
                            break;
                        }
                    }
                }
            }

            float outflow=Unit(exhale*5);
            float mist=outflow*Unit(.65f*force+.42f*effort+.43f);
            Fog=Unit(Fog+Step*(mist-Fog)*(mist>Fog?(Stage>=StressStage.Afraid?8:5):.85f));
            float lift=Inhaling || reflexInhale>0?force:0;
            float target=.62f*(LungAir-.55f)+lift-.34f*outflow*force;
            if(!Holding) Chest+=(target-Chest)*Step*(lift>0?15:6);
        }
        return started;
    }
}
