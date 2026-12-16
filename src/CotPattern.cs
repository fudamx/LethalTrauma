using System;

namespace LethalTrauma;

internal enum CotSurface { Plain, Vinyl, Steel, Chrome, Enamel, Plastic, Film }

// Sample in texture space, independently of Unity's gameplay random stream.
internal static class CotPattern
{
    internal static float Hash(int x,int y)
    {
        unchecked
        {
            uint h=(uint)x*0x9E3779B1u+(uint)y*0x85EBCA77u;
            h=(h^(h>>16))*0x7FEB352Du;
            h=(h^(h>>15))*0x846CA68Bu;
            return (h^(h>>16))/4294967296f;
        }
    }

    static float Mix(float a,float b,float f)=>a+(b-a)*f;
    static float Sat(float value)=>Math.Clamp(value,0,1);
    static float Noise(float x,float y)
    {
        int i=(int)x,j=(int)y;
        float u=x-i,v=y-j;
        u=u*u*(3-2*u);v=v*v*(3-2*v);
        return Mix(Mix(Hash(i,j),Hash(i+1,j),u),Mix(Hash(i,j+1),Hash(i+1,j+1),u),v);
    }

    internal static int Tint(int rgb,float gain,int stain=0,float amount=0)
    {
        int Channel(int shift)=>(int)Math.Clamp(Mix(((rgb>>shift)&255)*gain,(stain>>shift)&255,amount)+.5f,0,255);
        return (Channel(16)<<16)|(Channel(8)<<8)|Channel(0);
    }

    internal static (int albedo,float height,float metal,float ao,float smooth) Sample(
        CotSurface kind,int rgb,int x,int y,int size)
    {
        float u=(x+.5f)/size,v=(y+.5f)/size;
        float dx=Math.Min(u,1-u),dy=Math.Min(v,1-v),edge=Math.Min(dx,dy);
        float grit=Hash(x,y)-.5f,cloud=Noise(11*u,13*v)-.5f;
        float scratches=Sat((Noise(u*21,(v+u*.16f)*size)-.74f)*6);
        if(kind==CotSurface.Vinyl)
        {
            float grain=Noise(x*.49f,y*.49f)-.5f;
            float crease=Sat(1-edge*16)*(.67f+.65f*Noise(u*51,v*47));
            float contact=Sat((dx-.1f)*6)*Sat((dy-.17f)*5);
            float rub=contact*(.08f+.16f*cloud+.29f*scratches);
            float line=Math.Abs(edge-.037f);
            float seam=Sat(1-line*135);
            bool thread=line<.0026f && (dx<dy?y:x)%11<7;
            float gain=1+.1f*grit+.15f*cloud+.09f*grain-.24f*crease-.31f*seam;
            int color=Tint(rgb,gain,0x829BA6,rub*.53f);
            return (thread?0x7394A4:color,.39f*grain+.06f*grit-.33f*crease-.22f*seam+(thread?.25f:0),
                0,Sat(1-.42f*crease-.25f*seam),.32f+.065f*grain+.11f*grit+.26f*rub);
        }
        if(kind==CotSurface.Film)
        {
            float wrinkle=Noise(47*u,6*v)-.5f;
            return (Tint(rgb,1+.06f*cloud),.4f*wrinkle+.07f*grit,0,1,.46f+.12f*wrinkle);
        }
        float rim=Sat(1-edge*10);
        float grime=rim*Sat(.45f+cloud+grit*.55f);
        float scuff=scratches*(.12f+.78f*rim);
        if(kind==CotSurface.Plastic)
            return (Tint(rgb,1+.098f*grit+.09f*cloud-.38f*grime,0xC4BDAB,.43f*scuff),
                .095f*grit-.16f*scuff,0,1-.28f*grime,.33f+.08f*grit-.12f*grime);
        float chip=Sat((Noise(u*64,v*56)+grit*.34f+.52f*rim-.99f)*6+scuff);
        float rust=Sat((Noise(u*53,v*38)+.54f*grit+.49f*rim+.17f*cloud-1.08f)*5);
        float metal=kind==CotSurface.Chrome?.89f:kind==CotSurface.Steel?.65f:.09f;
        float gloss=kind==CotSurface.Chrome?.64f:kind==CotSurface.Steel?.39f:.28f;
        int paint=Tint(rgb,1+.11f*grit+.11f*cloud-.39f*grime,0x697078,chip);
        int worn=Tint(paint,1,0x9E4925,rust);
        return (worn,.051f*grit-.18f*chip+.16f*rust,Mix(metal,.94f,chip)*(1-rust),
            1-.37f*grime-.22f*rust,Mix(gloss,.51f,chip)+.1f*grit-.17f*rust-.06f*grime);
    }
}