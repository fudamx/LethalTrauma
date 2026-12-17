using System;
using System.Threading.Tasks;

namespace LethalTrauma;

// Snapshot ownership passes to the worker until completion. No Unity references.
internal sealed class BloodBatch
{
    internal struct Input
    {
        internal float age,size,x,y,z;
        internal Print kind;
        internal int style;
    }
    internal struct Output
    {
        internal float width,height,fade;
        internal int tile;
        internal bool distant;
    }
    internal const int Capacity=TraceRules.TrailLimit+TraceRules.SprayLimit;
    internal readonly Input[] input=new Input[Capacity];
    internal readonly Output[] output=new Output[Capacity];
    internal int count;
    static readonly ParallelOptions Options=new(){MaxDegreeOfParallelism=2};
    void Block(int block)
    {
        int end=Math.Min(count,(block+1)*128);
        for(int i=128*block;i<end;i++)
        {
            ref readonly var v=ref input[i];
            const float radius=TraceRules.DrawDistance+5;
            bool smear=v.style>=2;
            output[i]=new Output {
                distant=v.x*v.x+v.y*v.y+v.z*v.z>radius*radius,
                width=(smear?.124f*TraceRules.SmearWidth(v.age):.192f)*v.size,
                height=(smear?.26f:.192f)*v.size,
                fade=TraceRules.Fade(v.age),tile=TraceRules.Tile(v.kind,v.style,v.age)
            };
        }
    }
    internal void Run()
    {
        if(count>=256) Parallel.For(0,(count+127)/128,Options,Block);
        else RunSerial();
    }
    internal void RunSerial()
    {
        for(int i=0;i<count;i+=128) Block(i/128);
    }
}
