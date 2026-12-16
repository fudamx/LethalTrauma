using System;

namespace LethalTrauma;

// Negative keys reserve separate submeshes for printed panels.
internal static class CotPrint
{
    internal const int Bay=-1,Pump=-2,Blood=-3;
    const int Ink=0x141E22, Paper=0xECE7D2, Yellow=0xF5B91F, Red=0x80201D;
    // Seven rows of five dots, top to bottom.
    static string Glyph(char c)=>c switch
    {
        'A'=>"0E11111F111111",'B'=>"1E11111E11111E",'C'=>"0F10101010100F",
        'D'=>"1E11111111111E",'E'=>"1F10101E10101F",'L'=>"1010101010101F",
        'M'=>"111B1515111111",'N'=>"11191513111111",'O'=>"0E11111111110E",
        'P'=>"1E11111E101010",'S'=>"0F10100E01011E",'T'=>"1F040404040404",
        'Y'=>"11110A04040404",'0'=>"0E11131519110E",'1'=>"040C040404040E",
        '2'=>"0E11010204081F",'4'=>"02060A121F0202",'5'=>"1F101E0101110E",
        '7'=>"1F010204080808",'-'=>"0000001F000000",'/'=>"01010204081010",
        ' '=>"00000000000000",_=>throw new ArgumentException("Missing glyph: "+c)
    };

    internal static (int width,int height,int[] pixels) Draw(int id)
    {
        int w=id==Bay?512:256,h=id==Blood?256:128;
        var pixels=new int[w*h];
        void Rect(int x,int y,int width,int height,int color)
        {
            for(int j=y;j<y+height;j++)
            for(int i=x;i<x+width;i++) pixels[(h-1-j)*w+i]=color;
        }
        void Text(int x,int y,string text,int scale,int color)
        {
            foreach(char c in text)
            {
                string rows=Glyph(c);
                for(int j=0;j<7;j++)
                {
                    int bits=Convert.ToInt32(rows.Substring(2*j,2),16);
                    for(int i=0;i<5;i++)
                        if((bits&(16>>i))!=0) Rect(x+i*scale,y+j*scale,scale,scale,color);
                }
                x+=scale*6;
            }
        }
        void Barcode(int x,int y,int width,int height)
        {
            for(int i=0;i<width;i+=3)
                if(CotPattern.Hash(i,54)>.41f) Rect(x+i,y,3,height,Ink);
        }
        if(id==Blood)
        {
            Rect(0,0,w,h,Paper);
            Rect(7,7,242,55,Red);
            Text(23,14,"500 ML",6,Paper);
            Text(75,73,"TYPE O-",4,Ink);
            for(int i=0;i<=20;i++) Rect(9,71+i*8,i%5==0?51:25,3,Ink);
            Rect(143,109,18,61,Red);
            Rect(122,130,61,18,Red);
            Barcode(76,179,156,32);
            Text(79,217,"LT-042",4,Ink);
        }
        else
        {
            Rect(0,0,w,h,id==Bay?0x153557:Ink);
            for(int y=0;y<18;y++)
            for(int x=0;x<w;x++)
                Rect(x,y,1,1,(x+y)%48<24?Ink:Yellow);
            if(id==Bay)
            {
                Text(20,25,"MED-BAY 01",8,Paper);
                // Interruptions in the face of the stencil.
                foreach(int x in new[]{87,136,230,282,425}) Rect(x,25,2,56,0x153557);
                Rect(0,90,w,38,Paper);
                Text(15,98,"COMPANY / LT-042",3,Ink);
                Barcode(327,97,168,24);
            }
            else
            {
                Text(13,28,"MED-01",6,Paper);
                Rect(0,81,w,47,Paper);
                Text(10,94,"SN 042",3,Ink);
                Barcode(129,89,117,30);
            }
        }
        for(int i=0;i<pixels.Length;i++)
            pixels[i]=CotPattern.Tint(pixels[i],.94f+.08f*CotPattern.Hash(i%w,i/w));
        return (w,h,pixels);
    }
}