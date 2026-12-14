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
        System.Array.Fill(pixels,(Color32)new Color(0,0,0,0));
        var rng=new System.Random(271);
        tex.wrapMode=TextureWrapMode.Clamp;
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
                    // Tint once in the material. The map only modulates density.
                    float shade=Mathf.Lerp(.82f,1f,.55f*broad+.45f*d);
                    var colour=new Color(shade,shade,shade);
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
        // The opacity gradient gives each droplet a shallow normal profile.
        relief=new Texture2D(w,h,TextureFormat.RGBA32,false,true){wrapMode=TextureWrapMode.Clamp};
        var normals=new Color32[pixels.Length];
        for(int k=0;k<pixels.Length;k++)
        {
            if(pixels[k].a==0 || k<w || k>=pixels.Length-w || k%w==0 || k%w==w-1)
            {
                normals[k]=new Color32(128,128,255,255);
                continue;
            }
            float dx=(pixels[k-1].a-pixels[k+1].a)/255f;
            float dy=(pixels[k-w].a-pixels[k+w].a)/255f;
            var normal=new Vector3(dx,dy,1).normalized;
            normals[k]=new Color(.5f+.5f*normal.x,.5f+.5f*normal.y,.5f+.5f*normal.z,1);
        }
        relief.SetPixels32(normals);relief.Apply(false,true);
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
    // The visor is an inertial follower of localVisorTargetPoint. Store the
    // eye pose in that frame and submit a curved surface for this camera only.
    static Transform? glassAnchor;
    static Mesh? film;
    static Material? liquid;
    static readonly Color bloodTint=new Color32(61,4,6,255);
    static Texture2D? relief;
    const int Columns=32,Rows=18;
    static readonly Vector3[] positions=new Vector3[(Columns+1)*(Rows+1)];
    static readonly Vector2[] coords=new Vector2[positions.Length];
    static float lastLeft,lastRight;

    static void Curve(float left,float right)
    {
        if(film!=null && lastLeft==left && lastRight==right) return;
        lastLeft=left;lastRight=right;
        for(int j=0;j<=Rows;j++)
        for(int i=0;i<=Columns;i++)
        {
            float u=Mathf.Lerp(left,right,(float)i/Columns),v=(float)j/Rows;
            int k=j*(Columns+1)+i;
            float x=2*u-1,y=2*v-1;
            float z=1-.14f*x*x-.05f*y*y;
            coords[k]=new Vector2(u,v);
            positions[k]=new Vector3(x*z,y*z,z);
        }
        if(film==null)
        {
            film=new Mesh{name="LT inner visor"};
            film.MarkDynamic();
            var indices=new int[Columns*Rows*6];
            int t=0;
            for(int j=0;j<Rows;j++)
            for(int i=0;i<Columns;i++)
            {
                int a=j*(Columns+1)+i,b=a+Columns+1;
                indices[t++]=a;indices[t++]=b;indices[t++]=a+1;
                indices[t++]=a+1;indices[t++]=b;indices[t++]=b+1;
            }
            film.vertices=positions;
            film.triangles=indices;
        }
        else film.vertices=positions;
        film.uv=coords;
        film.RecalculateNormals();
        film.RecalculateTangents();
        // Writing positions during a wipe invalidates the previous bounds.
        film.bounds=new Bounds(Vector3.zero,Vector3.one*10f);
    }

    static void PrepareGlass()
    {
        var shader=Shader.Find("HDRP/Lit");
        if(shader==null || !shader.isSupported) return;
        spatter=Spatter();
        liquid=new Material(shader){name="LT visor droplets",renderQueue=3050};
        liquid.SetFloat("_SurfaceType",1);
        liquid.SetFloat("_BlendMode",0);
        liquid.SetFloat("_TransparentSortPriority",50);
        liquid.SetFloat("_TransparentZWrite",0);
        liquid.SetFloat("_EnableFogOnTransparent",0);
        // A new HDRP/Lit material defaults to no refraction. Keep specular
        // lighting subject to alpha so clear texels cannot reflect ship lights.
        liquid.SetFloat("_EnableBlendModePreserveSpecularLighting",0);
        liquid.SetFloat("_ReceivesSSRTransparent",0);
        liquid.SetFloat("_AlphaCutoffEnable",1);
        liquid.SetFloat("_AlphaCutoff",.001f);
        liquid.SetFloat("_Smoothness",.45f);
        liquid.SetFloat("_Metallic",0);
        liquid.SetFloat("_NormalScale",.35f);
        liquid.SetColor("_BaseColor",bloodTint);
        liquid.SetTexture("_BaseColorMap",spatter);
        liquid.SetTexture("_NormalMap",relief);
        UnityEngine.Rendering.HighDefinition.HDMaterial.ValidateMaterial(liquid);
        // HDRP validation can reset the blend factors to premultiplied alpha.
        liquid.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        liquid.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        liquid.SetInt("_ZWrite",0);
        liquid.SetShaderPassEnabled("TransparentDepthPrepass",false);
        liquid.SetShaderPassEnabled("TransparentDepthPostpass",false);
    }

    internal static void DrawBlood(PlayerControllerB p,TraumaState body)
    {
        var trail=Plugin.Instance?.trails;
        var cam=p.gameplayCamera;
        var visor=p.localVisor;
        if(!p.IsOwner || p.isPlayerDead || Native.Third || cam==null || visor==null ||
            trail==null || trail.glass*trail.scale<=.01f || trail.wiping>=1) return;
        if(liquid==null) PrepareGlass();
        if(liquid==null) return;
        if(glassAnchor==null || glassAnchor.parent!=visor)
        {
            if(glassAnchor!=null) Object.Destroy(glassAnchor.gameObject);
            glassAnchor=new GameObject("LT visor blood").transform;
            glassAnchor.SetParent(visor,false);
            glassAnchor.SetPositionAndRotation(cam.transform.position,cam.transform.rotation);
        }
        var target=p.localVisorTargetPoint;
        if(target!=null && target!=visor)
        {
            var relative=visor.rotation*Quaternion.Inverse(target.rotation);
            var eye=cam.transform.position;
            var lag=visor.position+relative*(eye-target.position)-eye;
            // Keep the curved surface clear of the near plane during teleports.
            glassAnchor.SetPositionAndRotation(eye+Vector3.ClampMagnitude(lag,.025f),
                Quaternion.RotateTowards(cam.transform.rotation,relative*cam.transform.rotation,7));
        }
        bool leftHand=(body.State()&Report.LostRightArm)!=0 || p.isHoldingObject;
        Curve(leftHand?trail.wiping:0,leftHand?1:1-trail.wiping);
        float depth=Mathf.Max(.165f,(cam.nearClipPlane+.035f)/.66f);
        float height=depth*Mathf.Tan(cam.fieldOfView*Mathf.Deg2Rad*.5f)*1.07f;
        var matrix=Matrix4x4.TRS(glassAnchor.position,glassAnchor.rotation,
            new Vector3(height*cam.aspect,height,depth));
        int layer=0;
        while(layer<32 && (cam.cullingMask&(1<<layer))==0) layer++;
        if(layer>=32) return;
        liquid.SetFloat("_AlphaRemapMax",Mathf.Clamp01(trail.glass*trail.scale));
        Graphics.DrawMesh(film,matrix,liquid,layer,cam,0,null,UnityEngine.Rendering.ShadowCastingMode.Off,false);
    }

    internal static void Glass(TraumaState b)
    {
        var old=GUI.color;
        var rect=new Rect(0,0,Screen.width,Screen.height);
        try
        {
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
        if(glassAnchor!=null) Object.Destroy(glassAnchor.gameObject);
        if(film!=null) Object.Destroy(film);
        if(liquid!=null) Object.Destroy(liquid);
        if(relief!=null) Object.Destroy(relief);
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
