using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

// Pixel display is part of the furniture, not a canvas in front of the camera.
internal sealed class BedsideScreen
{
    const int W=192,H=112;
    readonly Texture2D texture;
    readonly Material material;
    readonly Color32[] pixels=new Color32[W*H];
    readonly BedsideSignal signal=new();
    readonly static Color32 cyan=new(40,243,255,255), yellow=new(255,215,34,255),
        green=new(60,248,142,255), grid=new(14,43,57,255), black=new(3,10,19,255);
    float due,last;
    ulong previous=Cases.NoId;

    internal BedsideScreen(MeshRenderer glass)
    {
        texture=new Texture2D(W,H,TextureFormat.RGBA32,false)
        {
            name="LT bedside vitals", filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp
        };
        material=new Material(Shader.Find("HDRP/Unlit")){name="LT bedside LCD"};
        material.SetColor("_UnlitColor",Color.white);
        material.SetTexture("_UnlitColorMap",texture);
        material.SetFloat("_IncludeIndirectLighting",0);
        material.SetFloat("_EmissiveExposureWeight",0);
        glass.sharedMaterial=material;
        Update(Cases.NoId,0,3);
    }

    internal void Close()
    {
        Object.Destroy(texture);
        Object.Destroy(material);
    }

    internal void Update(ulong id,int reading,int stock)
    {
        float now=Time.time;
        if(previous==id && signal.Charges==stock && (id==Cases.NoId || now<due)) return;
        signal.Update(id,reading,stock,now-last);
        previous=id;
        last=now;due=now+.05f;
        System.Array.Fill(pixels,black);
        for(int x=5;x<187;x++)
        {
            if(x%10==0) Rect(x,20,1,39,grid);
            for(int y=20;y<60;y+=10) Pixel(x,y,grid);
        }
        Label("SpO2",8,96,cyan);
        Label("BPM",110,96,yellow);
        Number(signal.Oxygen,8,64,cyan);
        Number(signal.Bpm,110,64,yellow);
        Label("%",71,65,cyan);
        if(signal.Live)
        {
            int old=34;
            for(int x=6;x<186;x++)
            {
                int y=Mathf.Clamp(34+Mathf.RoundToInt(signal.Trace((185-x)*.012f)*22),20,58);
                Rect(x,Mathf.Min(old,y),1,Mathf.Abs(y-old)+2,green);
                old=y;
            }
        }
        else Label("STANDBY",68,34,cyan);
        for(int i=0;i<6;i++)
        {
            int x=7+i*30;
            Rect(x,5,26,9,i<signal.Charges?green:grid);
            if(signal.Charges==0)
            {
                Rect(x,5,26,9,new Color32(231,53,24,255));
                Rect(x+2,7,22,5,black);
            }
        }
        texture.SetPixels32(pixels);
        texture.Apply(false,false);
    }

    void Pixel(int x,int y,Color32 value)=>pixels[y*W+x]=value;
    void Rect(int x,int y,int width,int height,Color32 color)
    {
        for(int row=y;row<y+height;row++)
            for(int col=x;col<x+width;col++) Pixel(col,row,color);
    }

    // Three columns by five rows. Integer scaling keeps the numbers legible
    // through the game's low-resolution camera pass.
    void Glyph(char c,int x,int y,int size,Color32 color)
    {
        int mask=c switch
        {
            '0'=>0b111_101_101_101_111,'1'=>0b010_110_010_010_111,
            '2'=>0b111_001_111_100_111,'3'=>0b111_001_111_001_111,
            '4'=>0b101_101_111_001_001,'5' or 'S'=>0b111_100_111_001_111,
            '6'=>0b111_100_111_101_111,'7'=>0b111_001_010_010_010,
            '8'=>0b111_101_111_101_111,'9'=>0b111_101_111_001_111,
            '-'=>0b000_000_111_000_000,'p'=>0b000_111_101_111_100,
            'O'=>0b010_101_101_101_010,'B'=>0b110_101_110_101_110,
            'P'=>0b110_101_110_100_100,'M'=>0b101_111_111_101_101,
            'T'=>0b111_010_010_010_010,'A'=>0b010_101_111_101_101,
            'N'=>0b101_111_111_111_101,'D'=>0b110_101_101_101_110,
            'Y'=>0b101_101_010_010_010,'%'=>0b101_001_010_100_101,
            _=>0
        };
        for(int i=0;i<15;i++) if((mask&(1<<i))!=0)
            Rect(x+(2-i%3)*size,y+i/3*size,size,size,color);
    }
    void Label(string value,int x,int y,Color32 color)
    {
        foreach(char c in value) { Glyph(c,x,y,2,color); x+=8; }
    }
    void Number(int value,int x,int y,Color32 color)
    {
        for(int i=2;i>=0;i--)
        {
            if(!signal.Live || value>0 || i==2)
                Glyph(signal.Live?(char)('0'+value%10):'-',x+20*i,y,5,color);
            value/=10;
        }
    }
}