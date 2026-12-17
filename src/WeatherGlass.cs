using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace LethalTrauma;

internal static partial class Visor
{
    static Transform? shellRim;
    static Quaternion shellBase;
    static GlassImage rain=null!,steam=null!,marks=null!;
    static RawImage ghost=null!, upper=null!, lower=null!, periphery=null!;
    static Texture2D? edgeMask;
    static Texture2D? beads;
    static float wet, vapor, doubleSight;
    static bool immersed;

    internal static void RestoreRim()
    {
        RestorePosition();
        renderRim=rimAnchor=null;
        if(shellRim!=null) shellRim.localRotation=shellBase;
        shellRim=null;
    }

    static void ReleaseFrame()
    {
        if(previousFrame==null) return;
        previousFrame.Release();
        Object.Destroy(previousFrame);
        previousFrame=null;
    }

    static void ClearOptics()
    {
        RestoreRim();
        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering-=BeginRim;
        UnityEngine.Rendering.RenderPipelineManager.endCameraRendering-=EndRim;
        rimCamera=null;
        immersed=false;
        vapor=wet=doubleSight=0;
        if(edgeMask!=null) Object.Destroy(edgeMask);
        edgeMask=null;
        if(beads!=null) Object.Destroy(beads);
        if(lid!=null) Object.Destroy(lid);
        ReleaseFrame();
        nextDrop=0;
    }

    static void Opacity(RawImage image,float alpha)
    {
        var renderer=image.canvasRenderer;
        if(renderer.GetAlpha()!=alpha) renderer.SetAlpha(alpha);
    }

    static void BuildOptics(RectTransform root)
    {
        RawImage Layer(string name,Transform parent)
        {
            var image=Stretch(name,parent).gameObject.AddComponent<RawImage>();
            image.raycastTarget=false;
            image.color=Color.black;
            image.enabled=name!="Diplopia";
            return image;
        }
        rain=ImageLayer("Rain");
        steam=ImageLayer("Steam");
        marks=ImageLayer("Fractures");
        ghost=Layer("Diplopia",root);
        ghost.transform.SetAsFirstSibling();
        periphery=Layer("Peripheral vision",root);
        edgeMask=new Texture2D(256,256,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        var edge=new Color32[256*256];
        for(int i=0;i<edge.Length;i++)
        {
            float a=GlassRules.PeripheralAlpha(i%256/127.5f-1,i/256/127.5f-1);
            edge[i]=new Color32(0,0,0,(byte)(255*a));
        }
        edgeMask.SetPixels32(edge);
        edgeMask.Apply(false,true);
        periphery.texture=edgeMask;
        upper=Layer("Upper lid",root);
        lower=Layer("Lower lid",root);
        lid=new Texture2D(512,192,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var pixels=new Color32[512*192];
        for(int i=0;i<pixels.Length;i++)
        {
            float x=i%512/255.5f-1,y=i/512/191f;
            float a=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.02f,.24f,y+.24f*x*x));
            pixels[i]=new Color32(0,0,0,(byte)(255*a));
        }
        lid.SetPixels32(pixels);
        lid.Apply(false,true);
        upper.texture=lower.texture=lid;
        lower.uvRect=new Rect(0,1,1,-1);
        // Keep anchors and dimensions fixed. Scale about opposite edges without changing the quad.
        upper.rectTransform.pivot=new Vector2(.5f,1);
        lower.rectTransform.pivot=new Vector2(.5f,0);
        upper.rectTransform.anchoredPosition=lower.rectTransform.anchoredPosition=Vector2.zero;
    }

    static Texture2D? lid;
    static RenderTexture? previousFrame;
    const int W=384,H=216;
    static readonly Color32[] water=new Color32[W*H];
    static float nextDrop,rainStart;
    internal static bool RainingGlass=>wet>.01f || vapor>.01f;
    internal static void ClearRain(){vapor=wet=nextDrop=0;rainStart=Time.time;}

    static void Drips()
    {
        if(beads==null) beads=new Texture2D(W,H,TextureFormat.RGBA32,false){wrapMode=TextureWrapMode.Clamp};
        if(Time.time<nextDrop) return;
        nextDrop=Time.time+1f/30;
        System.Array.Clear(water,0,water.Length);
        for(int i=1;i<=140;i++)
        {
            float clock=(Time.time-rainStart)/(.85f+Mathf.Repeat(i*.743f,2.4f))+i*.618034f;
            float t=Mathf.Repeat(clock,1),seed=i*73.31f+Mathf.Floor(clock)*13.17f;
            float fade=Mathf.SmoothStep(0,1,Mathf.Min(t*6,(1-t)*4));
            float x=Mathf.Repeat(seed*7,W),y=Mathf.Repeat(seed*11,H+40)-t*t*(20+i%97);
            float radius=.9f+Mathf.Repeat(seed,1.8f);
            int length=3+(int)(t*(6+i%26));
            for(int j=-2;j<length;j++)
            {
                int row=(int)y+j;
                if((uint)row>=H) continue;
                float z=(float)j/length,center=x+Mathf.Sin(row*.12f+i)*1.4f;
                for(int k=-3;k<=3;k++)
                {
                    int col=(int)center+k;
                    if((uint)col>=W) continue;
                    float u=(col-center)/(radius*(1-.65f*z));
                    float a=fade*(1-Mathf.Abs(z))*Mathf.Clamp01(1-u*u-(j<0?j*j*.23f:0));
                    if(a<=0) continue;
                    byte v=(byte)(u<-.18f?240:j<2?178:75);
                    water[row*W+col]=new Color32(v,v,(byte)(v+12),(byte)(145*a));
                }
            }
        }
        beads.SetPixels32(water);
        beads.Apply(false,false);
    }

    static void DrawOptics(PlayerControllerB p,TraumaState body,Camera cam)
    {
        var life=body.Life;
        var weather=TimeOfDay.Instance;
        bool outside=!p.isInsideFactory && !p.isInHangarShipRoom && !StartOfRound.Instance.inShipPhase;
        bool showers=outside && weather!=null && (weather.currentLevelWeather==LevelWeatherType.Rainy ||
            weather.currentLevelWeather==LevelWeatherType.Stormy);
        if(immersed && !p.isUnderwater) {wet=1;rainStart=Time.time;nextDrop=0;}
        immersed=p.isUnderwater;
        wet=immersed?0:Mathf.MoveTowards(wet,showers?1:0,Time.deltaTime*(showers?1:.24f));
        bool plume=RespiratoryRig.InSteam && !immersed;
        vapor=Mathf.MoveTowards(vapor,plume?1:0,Time.deltaTime*(plume?1.6f:.13f));
        steam.enabled=vapor>.01f;
        if(steam.enabled)
        {
            if(mist==null) mist=Condensation();
            steam.texture=mist;
            steam.canvasRenderer.SetColor(new Color(.83f,.91f,1,.24f*Mathf.Clamp01(vapor)));
            steam.Sweep(Plugin.Instance?.trails.wiping??0,0,wipeLeft);
        }
        rain.enabled=wet>.01f;
        if(rain.enabled)
        {
            Drips();
            rain.texture=beads;
            rain.Sweep(Plugin.Instance?.trails.wiping??0,0,wipeLeft);
            Opacity(rain,.76f*wet);
        }
        marks.enabled=life.Scuffs>0;
        if(marks.enabled)
        {
            if(scratches==null) scratches=Scratches();
            marks.texture=scratches;
            Opacity(marks,life.Scuffs);
        }
        float opacity=(Plugin.Instance?.Psychology.Peripheral??0)*Plugin.Vignette.Value;
        Opacity(periphery,opacity>.001f?.98f*opacity:0);
        doubleSight=life.Down || life.Darkness>0 || life.Critical?0:Mathf.Max(life.Diplopia,life.Glitch*(.5f+.45f*Mathf.Sin(Time.time*49)))*Plugin.GlareScale;
        ghost.enabled=doubleSight>.003f && cam.targetTexture!=null;
        if(ghost.enabled)
        {
            // The game renders to a low-resolution texture before the overlay canvas.
            var rt=cam.targetTexture!;
            if(previousFrame==null || previousFrame.width!=rt.width || previousFrame.height!=rt.height)
            {
                ReleaseFrame();
                previousFrame=new RenderTexture(rt.width,rt.height,0);
            }
            var active=RenderTexture.active;
            try { Graphics.Blit(rt,previousFrame); }
            finally { RenderTexture.active=active; }
            ghost.texture=previousFrame;
            float t=Time.time;
            ghost.uvRect=new Rect(.008f+doubleSight*(.006f+.002f*Mathf.Sin(t*1.55f)),
                .008f+.004f*doubleSight*Mathf.Sin(t*1.22f+.73f),.984f,.984f);
            ghost.color=new Color(1,1,1,.29f*doubleSight);
        }
        if(life.Down || life.Darkness>0) ghost.enabled=steam.enabled=rain.enabled=marks.enabled=false;
        float close=life.Down || !Plugin.EyelidsEnabled.Value?life.Darkness:Mathf.Max(life.Darkness,Mathf.Max(.49f*life.Struggle,life.Lid));
        float alpha=close>.002f?1:0;
        Opacity(upper,alpha);
        Opacity(lower,alpha);
        if(alpha>0)
        {
            var top=new Vector3(1,.84f*close,1);
            var bottom=new Vector3(1,.53f*close,1);
            if(upper.transform.localScale!=top) upper.transform.localScale=top;
            if(lower.transform.localScale!=bottom) lower.transform.localScale=bottom;
        }
    }
}
