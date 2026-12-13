using System;
namespace LethalTrauma;

internal static class BreathSound
{
    internal const int Rate=24000;
    // Turbulent airflow shaped by a few broad vocal tract resonances.
    internal static float[] Make(int variant)
    {
        var random=new Random(2347+variant*173);
        double length=.78+.055*variant;
        var data=new float[(int)(Rate*length)];
        double[] a=new double[3],b=new double[3],x=new double[3],y=new double[3];
        double[] hz={475,1270,2540},width={215,490,850};
        for(int j=0;j<3;j++)
        {
            double r=Math.Exp(-Math.PI*width[j]/Rate);
            a[j]=2*r*Math.Cos(2*Math.PI*hz[j]*(.94+random.NextDouble()*.12)/Rate);
            b[j]=r*r;
        }
        double prev=0,peak=.001,flutter=0;
        for(int i=0;i<data.Length;i++)
        {
            double t=i/(data.Length-1.0),n=random.NextDouble()*2-1;
            double air=n-prev;
            prev=n;
            flutter=.998*flutter+.002*n;
            for(int j=0;j<3;j++)
            {
                double z=air+a[j]*x[j]-b[j]*y[j];
                y[j]=x[j];x[j]=z;
            }
            double env=Math.Pow(Math.Sin(Math.PI*t),1.35)*(1.36-t)*(.93+.07*Math.Sin(t*19+variant)+flutter*2);
            double sample=(x[0]*.37+x[1]*(.88-.36*t)+x[2]*.36)*env;
            peak=Math.Max(peak,Math.Abs(sample));
            data[i]=(float)sample;
        }
        for(int i=0;i<data.Length;i++) data[i]*=(float)(.84/peak);
        return data;
    }
}
