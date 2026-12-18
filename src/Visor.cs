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
        tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
    }
    static Transform? wrist;
    static SkinnedMeshRenderer? armMesh;
    static int side=-1;
    static Texture2D Condensation()
    {
        const int w=1024,h=576;
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,true)
        {
            wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear
        };
        var pixels=new Color32[w*h];
        var random=new System.Random(417);
        for(int y=0;y<h;y++) for(int x=0;x<w;x++)
        {
            float a=TraceRules.Condensation((x+.5f)/w,(y+.5f)/h,(float)random.NextDouble());
            pixels[y*w+x]=new Color32(192,211,214,(byte)Mathf.RoundToInt(255*a));
        }
        tex.SetPixels32(pixels);
        tex.Apply(true,true);
        return tex;
    }

    static Texture2D Scratches()
    {
        const int w=640,h=360;
        var tex=new Texture2D(w,h,TextureFormat.RGBA32,false);
        var pixels=new Color32[w*h];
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
        void Fracture(int x,int y,int endX,int endY)
        {
            int length=System.Math.Max(System.Math.Abs(endX-x),System.Math.Abs(endY-y));
            for(int j=0;j<length;j++)
            {
                int at=(y+(endY-y)*j/length)*w+x+(endX-x)*j/length;
                pixels[at]=new Color32(220,242,252,238);
                pixels[at-w]=new Color32(24,28,30,155);
            }
        }
        Fracture(639,284,596,271); Fracture(596,271,572,278);
        Fracture(572,278,520,246); Fracture(572,278,557,312);
        Fracture(557,312,561,331); Fracture(596,271,582,243);
        Fracture(582,243,585,228); Fracture(585,228,555,200);
        tex.SetPixels32(pixels);tex.Apply(false,true);return tex;
    }
    static Canvas? glassCanvas;
    static RectTransform? dome;
    static GlassImage? haze,drops,streak;
    static Transform? tracked;
    static Quaternion lastTarget;
    static Vector3 lag,speed,head,headSpeed;
    static int lastFrame;
    static float lightDue,brightness,desired;
    static readonly System.Collections.Generic.List<Light> lights=new();
    static bool wipeLeft;

    static RectTransform Stretch(string name,Transform parent,float margin=0)
    {
        var go=new GameObject(name,typeof(RectTransform));
        go.layer=parent.gameObject.layer;
        var rect=(RectTransform)go.transform;
        rect.SetParent(parent,false);
        rect.anchorMin=Vector2.one*-margin;
        rect.anchorMax=Vector2.one*(1+margin);
        rect.offsetMin=rect.offsetMax=Vector2.zero;
        return rect;
    }

    static GlassImage ImageLayer(string name)
    {
        var image=Stretch(name,dome!).gameObject.AddComponent<GlassImage>();
        image.raycastTarget=false;
        image.maskable=false;
        image.material=UnityEngine.UI.Graphic.defaultGraphicMaterial;
        return image;
    }

    static void BuildGlass()
    {
        // The ship HUD can be world-space, masked or disabled independently.
        // A root overlay must not inherit its camera, CanvasGroup or clip plane.
        var go=new GameObject("LT helmet glass",typeof(RectTransform),typeof(Canvas));
        var root=(RectTransform)go.transform;
        glassCanvas=go.GetComponent<Canvas>();
        glassCanvas.renderMode=RenderMode.ScreenSpaceCamera;
        glassCanvas.sortingOrder=-100;
        dome=Stretch("LT dome",root,.09f);
        haze=ImageLayer("Condensation");
        drops=ImageLayer("Spatter");
        streak=ImageLayer("Wipe trace");
        streak.trace=true;
        streak.texture=Texture2D.whiteTexture;
        BuildOptics(root);
    }

    static Camera? rimCamera;
    static Transform? rimAnchor,renderRim;
    static Vector3 savedRim;
    static bool drawingRim;

    internal static void FrameRim(PlayerControllerB player,Camera cam)
    {
        var rim=player.localVisor;
        var anchor=player.localVisorTargetPoint;
        if(rim==null || anchor==null || rim==anchor || anchor.IsChildOf(rim) ||
            !anchor.IsChildOf(cam.transform) || cam.transform.IsChildOf(rim)) return;
        if(rimCamera is null)
        {
            UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering+=BeginRim;
            UnityEngine.Rendering.RenderPipelineManager.endCameraRendering+=EndRim;
        }
        rimCamera=cam;rimAnchor=anchor;renderRim=rim;
    }

    static void BeginRim(UnityEngine.Rendering.ScriptableRenderContext context,Camera cam)
    {
        if(cam!=rimCamera || rimAnchor==null || renderRim==null || drawingRim) return;
        savedRim=renderRim.localPosition;
        drawingRim=true;
        // Open the rim at the vanilla 66-degree FOV without moving the anchor.
        renderRim.position=rimAnchor.position-cam.transform.forward*.022f;
    }

    static void EndRim(UnityEngine.Rendering.ScriptableRenderContext context,Camera cam)
    {
        if(cam==rimCamera) RestorePosition();
    }

    static void RestorePosition()
    {
        if(drawingRim && renderRim!=null) renderRim.localPosition=savedRim;
        drawingRim=false;
    }

    static void Follow(PlayerControllerB player,Camera cam)
    {
        var target=player.localVisorTargetPoint!=null?player.localVisorTargetPoint:cam.transform;
        var rim=player.localVisor;
        float dt=Mathf.Clamp(Time.unscaledDeltaTime,.001f,.05f);
        if(tracked!=target || Time.frameCount!=lastFrame+1)
        {
            tracked=target;lastTarget=target.rotation;head=headSpeed=lag=speed=Vector3.zero;
            lightDue=0;
        }
        lastFrame=Time.frameCount;
        var change=Quaternion.Inverse(target.rotation)*lastTarget;
        lastTarget=target.rotation;
        var relative=rim!=null?Quaternion.Inverse(target.rotation)*rim.rotation:Quaternion.identity;
        Vector3 Signed(Quaternion q)
        {
            var a=q.eulerAngles;
            return new Vector3(Mathf.DeltaAngle(0,a.x),Mathf.DeltaAngle(0,a.y),Mathf.DeltaAngle(0,a.z));
        }
        var velocity=Vector3.ClampMagnitude(Signed(change)/dt,480);
        var measured=Signed(relative);
        // The fast spring tracks head motion without modifying the aim ray.
        head=Vector3.SmoothDamp(head,velocity*.006f,ref headSpeed,.045f,140,dt);
        lag=Vector3.SmoothDamp(lag,head+velocity*.004f,ref speed,.115f,100,dt);
        var shell=Vector3.ClampMagnitude(lag,.45f)*HeadMotion.Gain;
        if(rim!=null && rim!=target && !target.IsChildOf(rim) && !cam.transform.IsChildOf(rim))
        {
            shellRim=rim;
            shellBase=rim.localRotation;
            rim.localRotation*=Quaternion.Euler(shell);
        }
        var angle=measured+shell;
        var size=((RectTransform)glassCanvas!.transform).rect.size;
        float x=Mathf.Clamp(angle.y*.007f,-.044f,.044f);
        float y=Mathf.Clamp(-angle.x*.009f,-.042f,.042f);
        dome!.anchoredPosition=new Vector2(x*size.x,y*size.y);
        float limit=Mathf.Min(1.7f,3.8f*size.y/Mathf.Max(1,size.x));
        dome.localRotation=Quaternion.Euler(0,0,Mathf.Clamp(angle.z-shell.y*.28f,-limit,limit));
    }

    static Color BloodColor(PlayerControllerB player,Camera cam,float opacity)
    {
        if(Time.unscaledTime>=lightDue)
        {
            lightDue=Time.unscaledTime+.1f;
            LightProbes.GetInterpolatedProbe(cam.transform.position,null,out var sh);
            desired=Mathf.Clamp01((sh[0,0]+sh[1,0]+sh[2,0])*.25f);
            player.GetComponentsInChildren(false,lights);
            foreach(var light in lights)
            {
                if(light==null || !light.isActiveAndEnabled || light.intensity<=0) continue;
                float distance=(cam.transform.position-light.transform.position).sqrMagnitude;
                if(distance<4) desired=Mathf.Max(desired,Mathf.Clamp01(light.intensity/(1+distance)));
            }
            lights.Clear();
            desired=Mathf.Max(desired,Plugin.Instance?.GlassLight??0);
        }
        brightness=Mathf.Lerp(brightness,desired,1-Mathf.Exp(-Time.unscaledDeltaTime*7));
        var tint=Color.Lerp(new Color32(40,3,4,255),new Color32(174,14,20,255),brightness);
        tint.a=opacity;
        return tint;
    }

    internal static string GlassStatus=>glassCanvas!=null && glassCanvas.gameObject.activeSelf?"on":"off";
    internal static void HideGlass()
    {
        if(glassCanvas!=null && glassCanvas.gameObject.activeSelf) glassCanvas.gameObject.SetActive(false);
    }

    static bool clearGlass;
    internal static void DrawGlass(PlayerControllerB p,TraumaState body)
    {
        var trail=Plugin.Instance?.trails;
        var cam=p.gameplayCamera;
        if(!p.IsOwner || p.isPlayerDead || Native.Third || cam==null || trail==null) {HideGlass();return;}
        float blood=Mathf.Sqrt(Mathf.Clamp01(trail.glass*trail.scale)),fog=Plugin.CondensationEnabled.Value?body.Life.Fog:0;
        float wipe=trail.wiping,dry=body.Life.DrySeconds;

        if(glassCanvas==null) { clearGlass=false; BuildGlass(); }
        if(glassCanvas!.targetDisplay!=cam.targetDisplay) glassCanvas.targetDisplay=cam.targetDisplay;
        if(glassCanvas.worldCamera!=cam) glassCanvas.worldCamera=cam;
        float plane=cam.nearClipPlane+.015f;
        if(!Mathf.Approximately(glassCanvas.planeDistance,plane)) glassCanvas.planeDistance=plane;
        var hud=HUDManager.Instance?.chatText?.canvas?.rootCanvas;
        int layer=hud!=null?hud.sortingLayerID:0,order=Mathf.Max(-32768,(hud!=null?hud.sortingOrder:0)-1);
        if(glassCanvas.sortingLayerID!=layer) glassCanvas.sortingLayerID=layer;
        if(glassCanvas.sortingOrder!=order) glassCanvas.sortingOrder=order;
        if(!glassCanvas!.gameObject.activeSelf) glassCanvas.gameObject.SetActive(true);
        Follow(p,cam);

        // Follow the moving rim every frame, but leave transparent overlays alone.
        var life=body.Life;
        bool clear=p.isInHangarShipRoom && !p.isUnderwater && !immersed && wet==0 && vapor==0 &&
            !RespiratoryRig.InSteam && life.Scuffs==0 && life.Lid==0 && life.Struggle==0 &&
            !life.Down && life.Darkness==0 && life.Glitch==0 && life.Diplopia==0 && blood<=.01f && fog<=.015f && dry==0 && wipe==0 &&
            (Plugin.Instance?.Psychology.Peripheral??0)==0;
        if(clear && clearGlass) return;
        clearGlass=clear;
        if(wipe>0) wipeLeft=(body.State()&Report.LostRightArm)!=0 || p.isHoldingObject;
        DrawOptics(p,body,cam);
        if(body.Life.Down || body.Life.Darkness>0)
        {
            haze!.canvasRenderer.SetAlpha(0);
            drops!.enabled=streak!.enabled=false;
            return;
        }
        // Renderer tint multiplies the immutable dome mesh without repopulating its 5917 vertices.
        if(fog>.015f && haze!.texture==null)
        {
            if(mist==null) mist=Condensation();
            haze.texture=mist;
        }
        Opacity(haze!,fog>.015f?GlassRules.FogOpacity(fog):0);
        drops!.enabled=blood>.01f;
        if(drops.enabled)
        {
            if(spatter==null) spatter=Spatter();
            drops.texture=spatter;
            drops.color=BloodColor(p,cam,blood);
            drops.uvRect=new Rect(Vector2.one*.06f-trail.splash*.32f+Vector2.up*trail.wash,Vector2.one*.88f);
            drops.Sweep(wipe,0,wipeLeft);
        }
        streak!.enabled=wipe>0 || dry>0;
        if(streak.enabled)
        {
            streak.color=new Color32(174,184,184,255);
            streak.Sweep(wipe,dry,wipeLeft);
        }
    }

    // Project the compact readout onto the visible wrist. Inspection remains independent of either arm.
    static TextMeshProUGUI? readout;
    static bool Watch(TraumaState b,PlayerControllerB p,TextMeshProUGUI source)
    {
        if(Native.Third || MenuVisible || p.gameplayCamera==null || b.LostArms==2) return false;
        var skin=b.Crawling?p.thisPlayerModel:p.thisPlayerModelArms;
        if(skin==null) return false;
        int wanted=b[Limb.LeftArm]==Condition.Missing?1:0;
        if(armMesh!=skin || side!=wanted)
        {
            armMesh=skin;side=wanted;wrist=null;
            foreach(var bone in skin.bones)
                if(bone!=null && bone.name==(side==0?"hand.L":"hand.R")){wrist=bone;break;}
        }
        if(wrist==null || wrist.parent==null) return false;
        var v=p.gameplayCamera.WorldToViewportPoint(Vector3.Lerp(wrist.position,wrist.parent.position,.24f));
        if(v.z<=0 || v.x<.09f || v.x>.91f || v.y<.08f || v.y>.7f) return false;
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
        int oxygen=Mathf.RoundToInt(b.Life.SpO2*100);
        if(oxygen!=lastOxygen || string.IsNullOrEmpty(readout.text))
        {
            readout.text=$"SpO2 {b.Life.SpO2:P0}";
            lastOxygen=oxygen;
        }
        if(!readout.enabled) readout.enabled=true;
        return true;
    }
    static GameObject? proxy;
    static SkinnedMeshRenderer? suit;
    internal static bool Visible {get;private set;}
    static readonly System.Collections.Generic.List<CanvasGroup> groups=new();
    static bool CanDisplay(TextMeshProUGUI label)
    {
        if(!label.isActiveAndEnabled || !label.gameObject.activeInHierarchy ||
            label.canvas==null || !label.canvas.isActiveAndEnabled || !label.canvas.rootCanvas.isActiveAndEnabled) return false;
        float opacity=label.color.a;
        for(var t=label.transform;t!=null;t=t.parent)
        {
            t.GetComponents(groups);
            bool stop=false;
            foreach(var group in groups)
            {
                if(!group.isActiveAndEnabled) continue;
                opacity*=group.alpha;
                stop|=group.ignoreParentGroups;
            }
            groups.Clear();
            if(stop) break;
        }
        return AuditRules.Visible(label.gameObject.activeInHierarchy,opacity);
    }
    internal static bool Submerged(PlayerControllerB p)=>p.isUnderwater && HUDManager.Instance!=null && HUDManager.Instance.setUnderwaterFilter;
    internal static void BeginFrame()
    {
        if(suit!=null && suit.enabled) suit.enabled=false;
    }
    internal static void Hide()
    {
        Visible=false;
        if(readout!=null && readout.enabled) readout.enabled=false;
        if(line!=null && line.enabled) line.enabled=false;
    }
    internal static void Close()
    {
        BeginFrame();
        Hide();
        EndMenu();
        ClearOptics();
        if(glassCanvas!=null) Object.Destroy(glassCanvas.gameObject);
        displayed=default;lastOxygen=-1;
        glassCanvas=null;dome=null;haze=drops=streak=null;tracked=null;
        lights.Clear();brightness=desired=lightDue=0;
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
    static int lastOxygen=-1;
    static (bool hold,int air,bool closed,int pulse,string inhale,string blink,string hint) displayed;
    static Transform? hudRoot,hudCorner;
    static float layoutDue;
    static int oldWidth,oldHeight;
    internal static void Show(TraumaState b,string message,string inhale,string blink)
    {
        var hud=HUDManager.Instance;
        if(hud==null || hud.chatText==null || hud.chatText.canvas==null) { Hide(); return; }
        var source=hud.chatText;
        var local=GameNetworkManager.Instance?.localPlayerController;
        if((local==null || !Watch(b,local,source)) && readout!=null && readout.enabled) readout.enabled=false;
        var meter=GameNetworkManager.Instance?.localPlayerController?.sprintMeterUI;
        var canvasRoot=source.canvas.rootCanvas.transform;
        if(canvasRoot!=hudRoot || hudCorner==null || !hudCorner.IsChildOf(canvasRoot))
        {
            hudRoot=canvasRoot;
            hudCorner=canvasRoot.Find("IngamePlayerHUD/TopLeftCorner");
        }
        var corner=hudCorner;
        var root=corner!=null?corner:source.canvas.transform;
        if(line==null || line.transform.parent!=root)
        {
            if(line!=null) Object.Destroy(line.gameObject);
            var obj=new GameObject("LT vitals",typeof(RectTransform));
            obj.layer=root.gameObject.layer;
            obj.transform.SetParent(root,false);
            line=obj.AddComponent<TextMeshProUGUI>();
            displayed=default;layoutDue=0;
            line.font=source.font;
            line.fontSharedMaterial=source.fontSharedMaterial;
            line.raycastTarget=false;
            line.enableWordWrapping=false;
            line.richText=false;
            line.alignment=TextAlignmentOptions.TopLeft;
            var layout=line.rectTransform;
            layout.pivot=layout.anchorMin=layout.anchorMax=new Vector2(0,1);
        }
        if(Time.unscaledTime>=layoutDue || Screen.width!=oldWidth || Screen.height!=oldHeight)
        {
            layoutDue=Time.unscaledTime+.15f;
            oldWidth=Screen.width;oldHeight=Screen.height;
            var rect=line.rectTransform;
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
            var size=new Vector2(canvas.rect.width*.43f,canvas.rect.height*.14f);
            if(rect.anchoredPosition3D!=position) rect.anchoredPosition3D=position;
            if(rect.sizeDelta!=size) rect.sizeDelta=size;

            float font=canvas.rect.height*.019f;
            if(line.fontSize!=font) line.fontSize=font;
        }
        if(!line.enabled) line.enabled=true;
        Color tint=b.Life.Air<.25f || b.Bleeding>0 ? new Color32(255,73,30,222):new Color32(255,132,48,192);
        if(line.color!=tint) line.color=tint;
        var hint=b.Treatment!=Care.None ? "" :
            message!="" ? message : (b.Regional&Report.Internal)!=0?"Internal bleeding":b.Bleeding>0 ? "Bleeding" : "";
        var next=b.Life.HudKey(inhale,blink,hint);
        if(displayed!=next)
        {
            displayed=next;
            var text=$"{(b.Life.Holding?"HOLD":"Air")} {b.Life.AirGauge} [{inhale}]    Blink {b.Life.EyeCue} [{blink}]\n{b.Life.PulseText}\n{hint}";
            if(line.text!=text) line.text=text;
        }
        Visible=CanDisplay(line);
    }
    internal static void Body(PlayerControllerB p)
    {
        var original=p.thisPlayerModel;
        if(original==null || original.sharedMesh==null) return;
        if(Rig.External(original)) { if(suit!=null) suit.enabled=false; return; }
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

// A small UI grid carries both spherical UV distortion and the moving alpha
// boundary. The original textures stay immutable throughout a wipe.
internal sealed class GlassImage : UnityEngine.UI.RawImage
{
    internal bool trace;
    float progress,dry;
    bool left;
    internal void Sweep(float phase,float remaining,bool fromLeft)
    {
        if(phase==progress && remaining==dry && left==fromLeft) return;
        progress=phase;dry=remaining;left=fromLeft;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(UnityEngine.UI.VertexHelper vh)
    {
        vh.Clear();
        const int cols=96,rows=60;
        var rect=rectTransform.rect;
        var uv=uvRect;
        Color32 tint=color;
        for(int j=0;j<=rows;j++)
        for(int i=0;i<=cols;i++)
        {
            float u=(float)i/cols,v=(float)j/rows;
            float x=2*u-1,y=2*v-1;
            float k=GlassRules.Dome(x,y);
            float arc=GlassRules.Arc(u,v,left);
            var col=tint;
            float alpha=trace?GlassRules.Streak(arc,v,progress,dry):GlassRules.Coverage(arc,progress);
            alpha*=GlassRules.Opening(x*1.18f,y*1.18f);
            col.a=(byte)Mathf.RoundToInt(tint.a*alpha);
            vh.AddVert(new Vector3(rect.x+rect.width*u,rect.y+rect.height*v,0),col,
                new Vector2(uv.x+uv.width*(.5f+.5f*x*k),uv.y+uv.height*(.5f+.5f*y*k)));
            if(i==0 || j==0) continue;
            int b=j*(cols+1)+i,a=b-cols-2;
            vh.AddTriangle(a,b-1,b);
            vh.AddTriangle(a,b,a+1);
        }
    }
}
