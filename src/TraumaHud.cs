using UnityEngine;

namespace LethalTrauma;

internal sealed class TraumaHud : PanelLayout
{
    private bool centered;
    private GUIStyle? style;
    private readonly LiveFont face = new();
    internal void Close() { face.Close(); style = null; }
    internal void FinalSeconds(float seconds)
    {
        var old = GUI.color;
        try
        {
            float fade = Mathf.Clamp((2.5f-seconds)/2.42f,0f,1f);
            if(fade<=0) return;
            var shade=Color.black;
            shade.a=fade*fade*(3-2*fade);
            GUI.color=shade;
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        }
        finally { GUI.color=old; }
    }
    private float scale, x0, y0;
    private static Color ColorOf(uint rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
    private Rect At(int x, int y, int w, int h) => new Rect(x0 + x*scale, y0 + y*scale, w*scale, h*scale);

    protected override void Box(int x, int y, int w, int h, uint color)
    {
        if (w <= 0) return;
        var tint = ColorOf(color);
        if (color == Ink) tint.a = .86f;
        else if (color == Card) tint.a = .78f;
        GUI.color = tint;
        GUI.DrawTexture(At(x, y, w, h), Texture2D.whiteTexture);
    }

    protected override void Label(int x, int y, int w, int size, string text, uint color, bool bold, bool right)
    {
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { padding = new RectOffset(), wordWrap = false, richText = false };
            face.Match(style);
        }
        style.fontSize = Mathf.RoundToInt(size * scale);
        style.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
        style.alignment = centered ? TextAnchor.MiddleCenter : right ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft;
        LiveFont.Fit(style,w*scale,text);
        style.normal.textColor = ColorOf(color);
        GUI.color = Color.white;
        // Warm phosphor halo and a slight offset on the red channel.
        var normal=style.normal.textColor;
        style.normal.textColor=new Color32(255,73,14,60);
        GUI.Label(At(x+1,y,w,size+10),text,style);
        style.normal.textColor=normal;
        GUI.Label(At(x, y, w, size + 10), text, style);
    }

    internal void Procedure(TraumaState body,string target)
    {
        var old=GUI.color;
        var depth=GUI.depth;
        try
        {
            GUI.depth=-9950;
            scale=Mathf.Min(Screen.width/480f,Screen.height/900f);
            x0=Screen.width*.5f-157*scale;
            y0=Screen.height*.5f+28*scale;
            centered=true;
            Box(0,0,314,45,Card);
            string who=target.Substring(0,System.Math.Min(16,target.Length));
            Label(6,0,302,16,ActionName(body.Treatment)+" / "+who,Text,true,false);
            Box(9,30,296,7,Edge);
            Box(9,30,Mathf.RoundToInt(296*body.Progress),7,Good);
        }
        finally { centered=false; GUI.color=old; GUI.depth=depth; }
    }

    // Composite after HDRP. Camera-space black can be lifted by fog or exposure.
    internal void Blackout(float alpha)
    {
        var old=GUI.color;
        try
        {
            var black=Color.black;
            black.a=alpha;
            GUI.color=black;
            GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        }
        finally { GUI.color=old; }
    }

    internal void Unconscious(Vitals life)
    {
        var old=GUI.color;
        var depth=GUI.depth;
        try
        {
            GUI.depth=-10000;
            scale=Mathf.Min(Screen.width/450f,Screen.height/850f);
            x0=Screen.width*.5f-160*scale;
            y0=Screen.height*.5f-29.5f*scale;
            centered=true;
            Label(0,0,320,22,"UNCONSCIOUS",Accent,true,false);
            Label(0,34,320,15,life.PulseText+"  /  "+Reason(life.Cause)+"  /  "+System.Math.Ceiling(life.TimeLeft)+" s",Muted,false,false);
        }
        finally { centered=false; GUI.color=old; GUI.depth=depth; }
    }

    internal void Impaired(float severity,bool eye)
    {
        var old=GUI.color;
        try
        {
            var c=Color.black;
            for(int i=0;i<24;i++)
            {
                float t=1-i/24f;
                c.a=severity*t*t*(eye?.8f:.33f);
                GUI.color=c;
                float w=Screen.width/48f;
                GUI.DrawTexture(new Rect(i*w,0,w+1,Screen.height),Texture2D.whiteTexture);
                if(eye) c.a*=.16f;
                GUI.color=c;
                GUI.DrawTexture(new Rect(Screen.width-(i+1)*w,0,w+1,Screen.height),Texture2D.whiteTexture);
            }
        }
        finally { GUI.color=old; }
    }

    internal void Dim(float severity)
    {
        var old=GUI.color;
        var shade=Color.black;
        shade.a=.94f*severity*severity*(3f-2f*severity);
        GUI.color=shade;
        GUI.DrawTexture(new Rect(0,0,Screen.width,Screen.height),Texture2D.whiteTexture);
        GUI.color=old;
    }
    private void Bag(MedicalKit bag, CaseMenu menu)
    {
        void Frame(int x,int y,int w,int h,bool hover,bool selected)
        {
            GUI.color=new Color32(32,23,70,(byte)(selected?125:73));
            GUI.DrawTexture(At(x,y,w,h),Texture2D.whiteTexture);
            uint c=hover?0xECE2FFu:selected?0xB9AAFFu:0x261B55u;
            Box(x,y,w,2,c); Box(x,y+h-2,w,2,c); Box(x,y,2,h,c); Box(x+w-2,y,2,h,c);
        }
        void Icon(Supply item,int x,int y)
        {
            GUI.color=Color.white;
            GUI.DrawTexture(At(x-50,y-50,100,100),SupplyImages.Get(item).texture);
        }
        Frame(0,0,CaseMenu.Width,CaseMenu.Height,false,false);
        Frame(371,8,40,40,menu.OverClose,false);
        Label(381,8,30,26,"X",0xDAD2FF,true,false);
        for(int i=0;i<4;i++)
        {
            int x=CaseMenu.Left(i),y=CaseMenu.Top(i);
            Frame(x,y,CaseMenu.W,CaseMenu.H,menu.Hover==i,bag.Selected==i);
            if(menu.Drag!=i && bag[i]!=Supply.Empty) Icon(bag[i],x+56,y+56);
        }
        if(menu.Drag>=0 && bag[menu.Drag]!=Supply.Empty) Icon(bag[menu.Drag],menu.MouseX,menu.MouseY);
    }

    internal void Black(float amount,bool soft=false)
    {
        if (amount <= 0f) return;
        var old = GUI.color;
        var depth = GUI.depth;
        try
        {
            GUI.depth = -10000;
            GUI.color = Color.black;
            int strips=amount>=1?1:48;
            float width=(float)Screen.width/strips;
            for(int i=0;i<strips;i++)
            {
                float x=(i+.5f)*2/strips-1;
                float curve=x*x*amount*(1-amount);
                float top=Mathf.Ceil(Screen.height*(.62f*amount+.59f*curve));
                float bottom=Mathf.Ceil(Screen.height*(.38f*amount+.37f*curve));
                if(soft)
                {
                    float feather=Screen.height*.009f*Mathf.Min(1,amount*10);
                    for(int j=0;j<6;j++)
                    {
                        GUI.color=new Color32(0,0,0,(byte)((6-j)*36));
                        GUI.DrawTexture(new Rect(i*width,top+j*feather,width+1,feather+1),Texture2D.whiteTexture);
                        GUI.DrawTexture(new Rect(i*width,Screen.height-bottom-(j+1)*feather,width+1,feather+1),Texture2D.whiteTexture);
                    }
                    GUI.color=Color.black;
                }
                GUI.DrawTexture(new Rect(i*width,0,width+1,top),Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(i*width,Screen.height-bottom,width+1,bottom),Texture2D.whiteTexture);
            }
        }
        finally { GUI.color = old; GUI.depth = depth; }
    }

    internal void Draw(TraumaState body, int health, bool onShip, bool expanded, string message, string statusKey, string careKey,
        string breathKey, string blinkKey, string cycleKey, CaseMenu menu, string pickup, string drop, string toggle, bool orbit)
    {
        scale = Mathf.Min(Screen.width / 610f, Mathf.Clamp(Screen.height / 940f, 0.75f, 2.5f));
        scale = Mathf.Min(scale, Screen.height / 450f);
        x0 = (Screen.width - Width*scale) * 0.5f;
        var oldDepth=GUI.depth;
        GUI.depth=-9900;
        y0 = expanded ? (Screen.height - Height*scale) * 0.5f : Screen.height * 0.12f;
        var old = GUI.color;
        try
        {
            if (menu.Same(body.Kit))
            {
                scale = CaseMenu.Scale;
                x0 = CaseMenu.OriginX;
                y0 = CaseMenu.OriginY;
                Bag(body.Kit,menu);
                if (message.Length > 0) Label(0,-32,420,15,message,Text,true,false);
            }
            else if (expanded) Full(body, health, onShip, careKey);
            else if (Visor.Visible) return;
            else if (body.Treatment==Care.None && (message.Length > 0 || body.Bleeding > 0))
                Strip(body, onShip, message, statusKey, careKey);
            if(menu.Open || expanded)
            {
                int width=menu.Open ? CaseMenu.Width : Width;
                int height=menu.Open ? CaseMenu.Height : Height;
                GUI.color=new Color32(10,4,0,36);
                for(int line=1;line<height;line+=3)
                    GUI.DrawTexture(At(0,line,width,1),Texture2D.whiteTexture);
            }
            if(Visor.Visible) return;
            scale = Mathf.Min(Screen.width / 610f, Mathf.Clamp(Screen.height / 940f, 0.75f, 2.5f));
            var anchor = World.ChatAnchor();
            scale *= .90f;
            x0 = Mathf.Clamp(anchor.x, 6, Screen.width - scale*BeltWidth - 6);
            y0 = Mathf.Clamp(anchor.y - (BeltHeight+9)*scale, 6, Screen.height - BeltHeight*scale - 6);
            Belt(body, breathKey, blinkKey);
        }
        finally { GUI.color = old; GUI.depth=oldDepth; }
    }
}
