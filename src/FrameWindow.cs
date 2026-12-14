using System;

namespace LethalTrauma;

// Collect only while diagnostics are visible. Reuse storage between windows.
internal sealed class FrameWindow
{
    readonly float[] milliseconds=new float[1024];
    int count;
    float sum;
    internal string Summary { get; private set; }="";
    internal void Reset()
    {
        count=0;
        sum=0;
        Summary="";
    }
    internal bool Add(float seconds)
    {
        if(!(seconds>0) || float.IsInfinity(seconds)) return false;
        float ms=seconds*1000;
        milliseconds[count++]=ms;
        sum+=ms;
        if(sum<2000 && count<milliseconds.Length) return false;
        Array.Sort(milliseconds,0,count);
        float p95=milliseconds[(95*count-1)/100];
        Summary=$"{count} frames | avg {sum/count:F2} ms | p95 {p95:F2} ms";
        count=0;
        sum=0;
        return true;
    }
}
