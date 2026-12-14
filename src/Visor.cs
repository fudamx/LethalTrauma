using UnityEngine;
using GameNetcodeStuff;
using TMPro;
using Object=UnityEngine.Object;
namespace LethalTrauma;
internal static partial class Visor
{
    static TextMeshProUGUI? line;
    static Texture2D? mist,scratches,spatter;
    static Texture2D Spatter()
    {
        const int w=2048,h=1152;
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
        var pixels=new Color32[w*h];
        var rng=new System.Random(271);
        tex.wrapMode=TextureWrapMode.Clamp;
        Color dark=new Color32(61,4,6,255),wet=new Color32(82,8,8,255);
        void Stamp(int x,int y,int radius,float length,float drift)
        {
            int extent=2*radius;
            int bottom=Mathf.CeilToInt(length*radius)+extent;
            for(int v=-bottom;v<=extent;v++)
            {
                if((uint)(y+v)>=h) continue;
                float down=-v/(float)radius;
                float t=length>0?Mathf.Clamp01(down/length):0;
                float axis=t*drift+.08f*Mathf.Sin(4*t+x)*t;
                for(int u=-extent;u<=extent;u++)
                {
                    if((uint)(x+u)>=w) continue;
                    float a=u/(float)radius;
                    if(down>2 && (Mathf.Abs(a-axis)>.62f || down>length+.62f)) continue;
                    float broad=Mathf.PerlinNoise(32+x*.1f+a*2,16+y*.1f+down*2);
                    float fine=Mathf.PerlinNoise(40+a*9,80+down*11+x);
                    float warp=.62f*(broad-.5f)+.21f*(fine-.5f);
                    float ray=Mathf.Max(0,Mathf.Sin(7*Mathf.Atan2(down,a)+broad*5));
                    float d=Mathf.Sqrt(a*a+down*down)+warp-.45f*ray*ray*ray*ray;
                    if(length>0)
                    {
                        float dx=a-axis,dy=down-length*t;
                        float width=.095f+.16f*(1-t)+.21f*Mathf.Pow(t,10)+.06f*broad;
                        float drip=Mathf.Sqrt(dx*dx+dy*dy)/width;
                        d=Mathf.Min(d,drip+.18f*warp);
                    }
                    float opacity=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(.61f,1.08f,d));
                    if(opacity<=0) continue;
                    // Feather away from the sight line even for long runs.
                    float cx=(x+u-w*.5f)/290,cy=(y+v-h*.5f)/215;
                    opacity*=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.6f,1.45f,cx*cx+cy*cy));
                    var colour=Color.Lerp(dark,wet,.55f*broad+.45f*d);
                    colour.a=opacity*(.94f-.22f*Mathf.Clamp01(d));
                    int index=(y+v)*w+x+u;
                    if(colour.a*255>pixels[index].a) pixels[index]=colour;
                }
            }
        }
        for(int i=0;i<32;i++)
        {
            int x=rng.Next(w),y=rng.Next(h),radius=rng.Next(14,44);
            if(Mathf.Abs(x-w/2)<285 && Mathf.Abs(y-h/2)<210) continue;
            Stamp(x,y,radius,i%3==0?rng.Next(3,8):0,(float)rng.NextDouble()-.5f);
            for(int k=0;k<12;k++)
            {
                float angle=(float)rng.NextDouble()*Mathf.PI*2;
                float reach=radius*(1.1f+3*(float)rng.NextDouble());
                Stamp(x+(int)(reach*Mathf.Cos(angle)),y+(int)(reach*Mathf.Sin(angle)),
                    rng.Next(2,10),k%5==0?2:0,0);
            }
        }
        tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
    }
    static Transform? wrist;
    static SkinnedMeshRenderer? armMesh;
    static int side=-1;
    static Texture2D Overlay(bool damage)
    {
        const int w=640,h=360;
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
        var pixels=new Color32[w*h];
        if(!damage)
        {
            for(int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float a=x*2f/w-1,b=y*2f/h-1;
                float edge=Mathf.SmoothStep(0,1,Mathf.Clamp01((a*a+b*b-.39f)*1.12f));
                pixels[y*w+x]=new Color32(192,211,214,(byte)(edge*(52+57*Mathf.PerlinNoise(x*.043f,y*.043f))));
            }
        }
        else
        {
            var rng=new System.Random(417);
            for(int i=0;i<26;i++)
            {
                int x=rng.Next(0,90),y=rng.Next(12,h-12),sign=i%2==0?1:-1;
                if(sign<0) x=w-1-x;
                float slope=(float)rng.NextDouble()*1.8f-.9f;
                int length=rng.Next(13,87);
                for(int j=0;j<length;j++,x+=sign)
                {
                    if(j%15==0) slope+=(float)rng.NextDouble()-.5f;
                    y+=Mathf.RoundToInt((j+1)*slope)-Mathf.RoundToInt(j*slope);
                    if(y<1 || y>=h-1) break;
                    pixels[y*w+x]=new Color32(225,217,192,(byte)(195*(1f-(float)j/length)));
                    pixels[(y-1)*w+x]=new Color32(24,18,16,63);
                }
            }
        }
        tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
    }
    internal static void Glass(TraumaState b)
    {
        var old=GUI.color;
        var rect=new Rect(0,0,Screen.width,Screen.height);
        try
        {
            var trail=Plugin.Instance?.trails;
            if(trail!=null && trail.glass*trail.scale>.01f)
            {
                if(spatter==null) spatter=Spatter();
                GUI.color=new Color(1,1,1,trail.glass*trail.scale);
                float left=trail.wiping;
                if((b.State()&Report.LostRightArm)==0 && GameNetworkManager.Instance.localPlayerController?.isHoldingObject!=true)
                    left=0;
                float width=1-trail.wiping;
                GUI.DrawTextureWithTexCoords(new Rect(left*Screen.width,0,width*Screen.width,Screen.height),
                    spatter,new Rect(left,0,width,1));
            }
            if(b.Life.Fog>.015f)
            {
                if(mist==null) mist=Overlay(false);
                GUI.color=new Color(1,1,1,b.Life.Fog);
                GUI.DrawTexture(rect,mist);
            }
            if(b.Life.Scuffs>0)
            {
                if(scratches==null) scratches=Overlay(true);
                GUI.color=new Color(1,1,1,b.Life.Scuffs);
                GUI.DrawTexture(rect,scratches);
            }
        }
        finally {GUI.color=old;}
    }

    // Project the compact readout onto the visible wrist. Inspection remains independent of either arm.
    static TextMeshProUGUI? readout;
    static void Watch(TraumaState b,PlayerControllerB p,TextMeshProUGUI source)
    {
        if(Native.Third || MenuVisible || p.gameplayCamera==null || b.LostArms==2) return;
        var skin=b.Crawling?p.thisPlayerModel:p.thisPlayerModelArms;
        if(skin==null) return;
        int wanted=b[Limb.LeftArm]==Condition.Missing?1:0;
        if(armMesh!=skin || side!=wanted)
        {
            armMesh=skin;side=wanted;wrist=null;
            foreach(var bone in skin.bones)
                if(bone!=null && bone.name==(side==0?"hand.L":"hand.R")){wrist=bone;break;}
        }
        if(wrist==null || wrist.parent==null) return;
        var v=p.gameplayCamera.WorldToViewportPoint(Vector3.Lerp(wrist.position,wrist.parent.position,.24f));
        if(v.z<=0 || v.x<.09f || v.x>.91f || v.y<.08f || v.y>.7f) return;
        var root=source.canvas.rootCanvas.transform;
        if(readout==null || readout.transform.parent!=root)
        {
            if(readout!=null) Object.Destroy(readout.gameObject);
            var obj=new GameObject("LT wrist",typeof(RectTransform));
            obj.layer=root.gameObject.layer;obj.transform.SetParent(root,false);
            readout=obj.AddComponent<TextMeshProUGUI>();
            readout.font=source.font;readout.fontSharedMaterial=source.fontSharedMaterial;
            readout.alignment=TextAlignmentOptions.Center;readout.raycastTarget=false;
        }
        var rect=readout.rectTransform;
        rect.anchorMax=rect.anchorMin=new Vector2(v.x,v.y);rect.anchoredPosition=Vector2.zero;
        float h=((RectTransform)root).rect.height;
        rect.sizeDelta=new Vector2(.19f*h,.06f*h);
        readout.fontSize=h*.015f;readout.color=new Color32(237,172,78,225);
        readout.text=$"{b.Life.Air:P0} O2";readout.enabled=true;
    }
    static GameObject? proxy;
    static SkinnedMeshRenderer? suit;
    internal static bool Visible {get;private set;}
    internal static bool Submerged(PlayerControllerB p)=>p.isUnderwater && HUDManager.Instance!=null && HUDManager.Instance.setUnderwaterFilter;
    internal static void Hide()
    {
        Visible=false;
        if(readout!=null) readout.enabled=false;
        if(line!=null) line.enabled=false;
        if(suit!=null) suit.enabled=false;
    }
    internal static void Close()
    {
        Hide();
        EndMenu();
        if(spatter!=null) Object.Destroy(spatter);
        if(mist!=null) Object.Destroy(mist);
        if(scratches!=null) Object.Destroy(scratches);
        if(readout!=null) Object.Destroy(readout.gameObject);
        armMesh=null;wrist=null;side=-1;
        if(window!=null) Object.Destroy(window.gameObject);
        board=null; stock=null; ui=null; failed=false;
        if(line!=null) Object.Destroy(line.gameObject);
        if(proxy!=null) Object.Destroy(proxy);
    }
    internal static void Show(TraumaState b,string message,string inhale,string blink)
    {
        var hud=HUDManager.Instance;
        if(hud==null || hud.chatText==null || hud.chatText.canvas==null) return;
        var source=hud.chatText;
        var local=GameNetworkManager.Instance?.localPlayerController;
        if(local!=null) Watch(b,local,source);
        var meter=GameNetworkManager.Instance?.localPlayerController?.sprintMeterUI;
        var corner=source.canvas.rootCanvas.transform.Find("IngamePlayerHUD/TopLeftCorner");
        var root=corner!=null?corner:source.canvas.transform;
        if(line==null || line.transform.parent!=root)
        {
            if(line!=null) Object.Destroy(line.gameObject);
            var obj=new GameObject("LT vitals",typeof(RectTransform));
            obj.layer=root.gameObject.layer;
            obj.transform.SetParent(root,false);
            line=obj.AddComponent<TextMeshProUGUI>();
            line.font=source.font;
            line.fontSharedMaterial=source.fontSharedMaterial;
            line.raycastTarget=false;
            line.enableWordWrapping=false;
            line.richText=false;
            line.alignment=TextAlignmentOptions.TopLeft;
        }
        var rect=line.rectTransform;
        rect.pivot=new Vector2(0,1);
        rect.anchorMin=rect.anchorMax=new Vector2(0,1);
        rect.localRotation=Quaternion.identity;
        var canvas=(RectTransform)source.canvas.rootCanvas.transform;
        var position=new Vector3(46f,-204f,-13f);
        if(meter!=null && meter.transform.parent==root)
        {
            var gauge=meter.rectTransform;
            var middle=root.InverseTransformPoint(gauge.TransformPoint(gauge.rect.center));
            float radius=gauge.rect.height*Mathf.Abs(gauge.localScale.y)*.5f;
            var bounds=((RectTransform)root).rect;
            position=new Vector3(middle.x-bounds.xMin-radius*1.14f,
                middle.y-bounds.yMax-radius-8f,middle.z);
        }
        else if(corner==null) position=new Vector3(canvas.rect.width*.052f,-canvas.rect.height*.375f,0f);
        rect.anchoredPosition3D=position;
        rect.sizeDelta=new Vector2(canvas.rect.width*.43f,canvas.rect.height*.14f);
        line.enabled=true;
        line.fontSize=canvas.rect.height*.019f;
        line.color=b.Life.Air<.25f || b.Bleeding>0 ? new Color32(255,73,30,222):new Color32(255,132,48,192);
        var hint=b.Treatment!=Care.None ? "" :
            message!="" ? message : (b.Regional&Report.Internal)!=0?"Internal bleeding":b.Bleeding>0 ? "Bleeding" : "";
        line.text=$"Air {b.Life.AirGauge} [{inhale}]    Blink {b.Life.EyeCue} [{blink}]\n{b.Life.PulseText}\n{hint}";
        Visible=true;
    }
    internal static void Body(PlayerControllerB p)
    {
        var original=p.thisPlayerModel;
        if(original==null || original.sharedMesh==null) return;
        if(Rig.External(original)) return;
        if(proxy==null)
        {
            proxy=new GameObject("LT external suit");
            suit=proxy.AddComponent<SkinnedMeshRenderer>();
            suit.updateWhenOffscreen=true;
        }
        var t=proxy.transform;
        t.SetPositionAndRotation(original.transform.position,original.transform.rotation);
        t.localScale=original.transform.lossyScale;
        suit!.sharedMesh=original.sharedMesh;
        suit.rootBone=original.rootBone;
        suit.bones=original.bones;
        suit.sharedMaterials=original.sharedMaterials;
        suit.localBounds=new Bounds(Vector3.zero,Vector3.one*12f);
        suit.enabled=true;
    }
}
