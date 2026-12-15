using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace LethalTrauma;

internal static partial class Visor
{
    static Transform? shellRim;
    static Quaternion shellBase;
    static RawImage rain=null!, marks=null!, ghost=null!, upper=null!, lower=null!;
    static Texture2D? beads;
    static float wet, doubleSight;

    internal static void RestoreRim()
    {
        if(shellRim!=null) shellRim.localRotation=shellBase;
        shellRim=null;
    }

    static void ClearOptics()
    {
        RestoreRim();
        wet=doubleSight=0;
        if(beads!=null) Object.Destroy(beads);
    }

    static void BuildOptics(RectTransform root)
    {
        RawImage Layer(string name,Transform parent)
        {
            var image=Stretch(name,parent).gameObject.AddComponent<RawImage>();
            image.raycastTarget=false;
            image.color=Color.black;
            image.enabled=false;
            return image;
        }
        rain=Layer("Rain",dome!);
        marks=Layer("Fractures",dome!);
        ghost=Layer("Diplopia",root);
        ghost.transform.SetAsFirstSibling();
        upper=Layer("Upper lid",root);
        lower=Layer("Lower lid",root);
    }

    static Texture2D RainTexture()
    {
        const int w=768,h=432;
        var pixels=new Color32[w*h];
        var random=new System.Random(319);
        for(int i=0;i<220;i++)
        {
            int x=random.Next(8,w-8),y=random.Next(14,h-14),r=random.Next(2,7);
            for(int j=-2*r;j<=2*r;j++)
            for(int k=-r;k<=r;k++)
            {
                float nx=(float)k/r,ny=(float)j/(r*2);
                float edge=nx*nx+ny*ny;
                if(edge>1) continue;
                float glint=Mathf.Clamp01(1-5*((nx+.37f)*(nx+.37f)+(ny-.46f)*(ny-.46f)));
                byte value=(byte)Mathf.Lerp(ny>0?60:180,255,glint);
                pixels[(y+j)*w+x+k]=new Color32(value,value,value,(byte)(22+95*edge+150*glint));
            }
        }
        var texture=new Texture2D(w,h,TextureFormat.RGBA32,false);
        texture.SetPixels32(pixels);
        texture.Apply(false,true);
        return texture;
    }

    static void DrawOptics(PlayerControllerB p,TraumaState body,Camera cam)
    {
        var life=body.Life;
        var weather=TimeOfDay.Instance;
        bool outside=!p.isInsideFactory && !p.isInHangarShipRoom && !StartOfRound.Instance.inShipPhase;
        bool showers=outside && weather!=null && (weather.currentLevelWeather==LevelWeatherType.Rainy ||
            weather.currentLevelWeather==LevelWeatherType.Stormy);
        wet=Mathf.MoveTowards(wet,showers || p.isUnderwater?1:0,Time.deltaTime*(showers?1:.32f));
        rain.enabled=wet>.01f;
        if(rain.enabled)
        {
            if(beads==null) beads=RainTexture();
            rain.texture=beads;
            rain.uvRect=new Rect(0,Mathf.Repeat(Time.time*.106f,1),1,1);
            rain.color=new Color(1,1,1,.76f*wet);
        }
        marks.enabled=life.Scuffs>0;
        if(marks.enabled)
        {
            if(scratches==null) scratches=Scratches();
            marks.texture=scratches;
            marks.color=new Color(1,1,1,life.Scuffs);
        }
        doubleSight=Mathf.MoveTowards(doubleSight,body.Dizziness*Plugin.GlareScale,Time.deltaTime*1.7f);
        ghost.enabled=doubleSight>.003f && cam.targetTexture!=null;
        if(ghost.enabled)
        {
            // The game renders to a low-resolution texture before the overlay canvas.
            ghost.texture=cam.targetTexture;
            float t=Time.time;
            ghost.uvRect=new Rect(.008f+doubleSight*(.006f+.002f*Mathf.Sin(t*1.55f)),
                .008f+.004f*doubleSight*Mathf.Sin(t*1.22f+.73f),.984f,.984f);
            ghost.color=new Color(1,1,1,.29f*doubleSight);
        }
        float close=Mathf.Max(life.Lid,life.Squint);
        upper.enabled=lower.enabled=close>.002f;
        if(upper.enabled)
        {
            upper.rectTransform.anchorMin=new Vector2(0,1-.64f*close);
            lower.rectTransform.anchorMax=new Vector2(1,.37f*close);
        }
    }
}
