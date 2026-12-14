using System;

namespace LethalTrauma;

internal enum CrawlStyle { Prone, Tripod, Paired, Single, SameSide, Diagonal, LegPush, Spine }

// Side signs are in player space (-1 left, +1 right). A phase of zero
// starts with the hand forward and the knee gathered under the hip.
internal readonly struct CrawlPattern
{
    internal readonly CrawlStyle Style;
    internal readonly int Arm,Leg;
    internal readonly bool HasLeftArm,HasRightArm,HasLeftLeg,HasRightLeg;
    internal CrawlPattern(Report state)
    {
        HasLeftArm=(state&Report.LostLeftArm)==0;
        HasRightArm=(state&Report.LostRightArm)==0;
        HasLeftLeg=(state&Report.LostLeftLeg)==0;
        HasRightLeg=(state&Report.LostRightLeg)==0;
        Arm=HasLeftArm==HasRightArm?0:HasLeftArm?-1:1;
        Leg=HasLeftLeg==HasRightLeg?0:HasLeftLeg?-1:1;
        if(HasLeftLeg && HasRightLeg) Style=CrawlStyle.Prone;
        else if(Leg==0)
            Style=Arm!=0?CrawlStyle.Single:HasLeftArm?CrawlStyle.Paired:CrawlStyle.Spine;
        else if(Arm==0) Style=HasLeftArm?CrawlStyle.Tripod:CrawlStyle.LegPush;
        else Style=Arm==Leg?CrawlStyle.SameSide:CrawlStyle.Diagonal;
    }

    internal float Frequency=>Style switch
    {
        CrawlStyle.Tripod=>.82f, CrawlStyle.Paired=>1.12f, CrawlStyle.Single=>.94f,
        CrawlStyle.SameSide=>1.05f, CrawlStyle.Diagonal=>1.17f,
        CrawlStyle.LegPush=>.93f, CrawlStyle.Spine=>1.65f, _=>.85f
    };

    internal float HandPhase(float phase,bool left)
    {
        // On three supports, pull with the hand opposite the pushing leg first.
        if((Style==CrawlStyle.Tripod && left==(Leg<0)) || (Style==CrawlStyle.Prone && !left))
            return phase+MathF.PI;
        return phase;
    }

    internal float Bias=>Style switch
    {
        CrawlStyle.SameSide=>-.115f*Leg, CrawlStyle.Single=>-.085f*Arm,
        CrawlStyle.LegPush=>-.085f*Leg, CrawlStyle.Tripod=>-.055f*Leg,
        CrawlStyle.Diagonal=>-.032f*Leg, _=>0
    };

    internal float Pulse(float phase)
    {
        float s=MathF.Sin(phase);
        // Keep roughly the same mean speed across stroke widths. The second
        // hand can pull on recovery, but cannot use the leg a second time.
        if(Style==CrawlStyle.Tripod)
            return (s>0?2.75f:1.55f)*MathF.Pow(MathF.Abs(s),2.5f);
        if(Style==CrawlStyle.SameSide || Style==CrawlStyle.Spine)
            return 5.2f*MathF.Pow(Math.Max(0,s),4);
        return 4.3f*MathF.Pow(Math.Max(0,s),2.5f);
    }

    internal void Steer(ref float x,ref float y,float impulse)
    {
        float angle=Bias*Math.Clamp(impulse*.45f,0,1)*Math.Sign(y);
        float c=MathF.Cos(angle),s=MathF.Sin(angle),old=x;
        x=c*x+s*y;
        y=c*y-s*old;
    }
}

// One clock per controller, shared by movementSpeed reads and the LateUpdate pose.
// It must keep time through recovery, even when the controller barely moves.
internal sealed class CrawlMotor
{
    int lastFrame=-1;
    Report loss;
    internal float Phase {get;private set;}
    internal float Drive {get;private set;}
    internal float Weight {get;private set;}
    internal void Reset()
    {
        Phase=Drive=Weight=0;
        lastFrame=-1;
    }

    internal void Step(Report state,int frame,float dt,bool moving)
    {
        state&=Report.Loss;
        if(lastFrame==frame && loss==state) return;
        if(lastFrame!=frame-1 || loss!=state) Reset();
        lastFrame=frame;
        loss=state;
        dt=Math.Clamp(dt,0,.1f);
        Weight=Math.Clamp(Weight+(moving?7:-9)*dt,0,1);
        if(!moving)
        {
            Drive=0;
            if(Weight==0) Phase=0;
            return;
        }
        var pattern=new CrawlPattern(state);
        // Integrate short steps so a slow frame can't skip a narrow push.
        int steps=Math.Max(1,(int)MathF.Ceiling(dt*120));
        float step=dt/steps;
        for(int i=0;i<steps;i++)
        {
            Phase=(Phase+2*MathF.PI*pattern.Frequency*step)%(2*MathF.PI);
            float force=pattern.Pulse(Phase);
            float rate=force>Drive?34f:16f;
            Drive+=(force-Drive)*(1-MathF.Exp(-rate*step));
        }
    }
}
