using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.UI;

namespace LethalTrauma;

// One canvas graphic, one set of cached bones. Limb groups follow the wire order.
internal sealed class BodyPaperdollWidget : MaskableGraphic
{
    static BodyPaperdollWidget? live;
    static readonly string[] Names={
        "thigh.L","shin.L","foot.L","toe.L","thigh.R","shin.R","foot.R","toe.R",
        "arm.L_upper","arm.L_lower","hand.L","finger3.L","arm.R_upper","arm.R_lower","hand.R","finger3.R",
        "spine","spine.002","spine.003","spine.004"};
    readonly Transform[] bones=new Transform[20];
    readonly Vector2[] points=new Vector2[20];
    readonly byte[] status=new byte[15];
    readonly Image?[] originals=new Image?[6];
    readonly CanvasGroup?[] groups=new CanvasGroup?[6];
    readonly float[] opacity=new float[6];
    SkinnedMeshRenderer? model;
    float next,lastPose,phase,prone,duck,reach;
    readonly Vector3[] raw=new Vector3[20];
    byte pulse;
    bool released;
    readonly bool[] wasEnabled=new bool[6];

    // Damage animations rewrite SelfRed's CanvasGroup even while the pose is stationary.
    void HideOriginals()
    {
        for(int i=0;i<originals.Length;i++)
        {
            var image=originals[i];
            if(image==null) continue;
            if(image.enabled) image.enabled=false;
            var group=groups[i];
            if(group!=null && group.alpha!=0) group.alpha=0;
        }
    }

    internal static void Close()
    {
        if(live!=null)
        {
            live.Release();
            live.gameObject.SetActive(false);
            Destroy(live.gameObject);
        }
        live=null;
    }
    void Release()
    {
        if(released) return;
        released=true;
        Canvas.preWillRenderCanvases-=HideOriginals;
        for(int i=0;i<originals.Length;i++)
        {
            var group=groups[i];
            if(originals[i]!=null) originals[i]!.enabled=wasEnabled[i];
            if(group==null) continue;
            group.alpha=opacity[i]<0?1:opacity[i];
            if(opacity[i]<0) Destroy(group);
        }
    }
    protected override void OnDestroy() { Release(); base.OnDestroy(); }

    static void Bind(PlayerControllerB player)
    {
        Close();
        var meter=player.sprintMeterUI;
        var mesh=player.thisPlayerModel;
        if(!meter || !mesh) return;
        var corner=meter.transform.parent;
        var self=corner.Find("Self")?.GetComponent<Image>();
        if(self==null) return;
        var rig=mesh.bones;
        var go=new GameObject("LT BodyPaperdoll",typeof(RectTransform));
        go.layer=meter.gameObject.layer;
        go.transform.SetParent(corner,false);
        var w=live=go.AddComponent<BodyPaperdollWidget>();
        go.AddComponent<CanvasGroup>().alpha=1f;
        w.raycastTarget=false;
        w.model=mesh;
        foreach(var bone in rig)
        {
            if(!bone) continue;
            int index=System.Array.IndexOf(Names,bone.name);
            if(index>=0) w.bones[index]=bone;
        }
        foreach(var bone in w.bones) if(!bone) { Close(); return; }
        var rect=w.rectTransform;
        rect.sizeDelta=new Vector2(102,102);
        var center=corner.InverseTransformPoint(meter.rectTransform.TransformPoint(meter.rectTransform.rect.center));
        // Use the ring's local centre once. Only joint directions change during animation.
        rect.anchorMin=rect.anchorMax=((RectTransform)corner).pivot;
        rect.anchoredPosition3D=new Vector3(center.x,center.y,self.rectTransform.localPosition.z);
        rect.localScale=Vector3.one*.84f;
        w.originals[0]=self;
        w.originals[1]=corner.Find("SelfRed")?.GetComponent<Image>();
        var glow=corner.Find("RedGlowBodyParts");
        if(glow) for(int i=0;i<4 && i<glow.childCount;i++) w.originals[2+i]=glow.GetChild(i).GetComponent<Image>();
        for(int i=0;i<w.originals.Length;i++)
        {
            var image=w.originals[i];
            if(image==null) continue;
            // The HUD animator drives Image.enabled even after binding.
            var group=image.GetComponent<CanvasGroup>();
            w.wasEnabled[i]=image.enabled;
            w.opacity[i]=group==null?-1:group.alpha;
            if(group==null) group=image.gameObject.AddComponent<CanvasGroup>();
            w.groups[i]=group;
            group.alpha=0;
        }
        w.HideOriginals();
        Canvas.preWillRenderCanvases+=w.HideOriginals;
    }

    static float retry;
    internal static void Draw(PlayerControllerB player,TraumaState body)
    {
        float now=Time.unscaledTime;
        if(live==null || live.model!=player.thisPlayerModel)
        {
            if(now<retry) return;
            retry=now+1;
            Bind(player);
        }
        var w=live;
        if(w==null || now<w.next) return;
        w.next=now+1f/40;
        bool dirty=false;
        bool crawl=body.Crawling;
        bool low=player.isCrouching && !crawl;
        float dt=Mathf.Min(.08f,now-w.lastPose);
        w.lastPose=now;
        w.prone=Mathf.MoveTowards(w.prone,crawl?1:0,dt*7);
        w.duck=Mathf.MoveTowards(w.duck,low?1:0,dt*7);
        float speed=player.thisController.velocity.magnitude;
        if(speed>.08f) w.phase+=dt*Mathf.Min(12,speed*3.4f);
        float wave=Mathf.Sin(w.phase)*Mathf.Clamp01(speed);
        var basis=player.transform.worldToLocalMatrix;
        for(int i=0;i<20;i++)
        {
            if(!w.bones[i]) { Close(); return; }
            w.raw[i]=basis.MultiplyPoint3x4(w.bones[i].position);
        }
        // The pelvis is the origin. Only directions, never the skeleton's position, drive the suit.
        Vector2 Pose(Vector2 high,Vector2 crouched,Vector2 prone)=>
            high+(crouched-high)*w.duck+(prone-high)*w.prone;
        void Set(int i,Vector2 value)
        {
            if((value-w.points[i]).sqrMagnitude<.025f) return;
            w.points[i]=value;
            dirty=true;
        }
        // A frontal view foreshortens forward motion without crossing the midline.
        float breath=Mathf.Clamp(body.Life.Chest,-1,1)*1.3f+.44f*Mathf.Sin(now*2.7f);
        float tilt=Mathf.Clamp((w.raw[18].x-w.raw[16].x)*6,-1,1);
        w.reach=Mathf.MoveTowards(w.reach,player.isHoldingObject?1:0,dt*8);
        var upper=Pose(new Vector2(tilt-1,21+breath),new Vector2(-1,16+breath),new Vector2(-1,8+breath*.4f));
        Set(16,Vector2.zero);
        Set(17,upper*.50f);
        Set(18,upper);
        Set(19,upper+new Vector2(-.6f,11.3f));
        for(int j=0;j<2;j++)
        {
            int k=j*4, side=j*2-1;
            float stride=side*wave;
            float lift=Mathf.Clamp01(stride+(w.raw[k+2].y-w.raw[6-k].y)*.8f);
            float swing=Mathf.Clamp(-stride+(w.raw[k+2].z-w.raw[k].z)*.35f,-1,1);
            float forward=Mathf.Max(0,swing);
            var hip=new Vector2(side*3.9f,-1.7f);
            var knee=Pose(new Vector2(side*(4.2f+lift),-19+lift*6),new Vector2(side*10,-8+stride*3),new Vector2(side*12,-4+stride*3));
            var ankle=Pose(new Vector2(side*4.3f,-36+lift*12-stride*2),new Vector2(side*7,-22+lift*6),new Vector2(side*8,-12+stride*4));
            Set(k,hip); Set(k+1,knee); Set(k+2,ankle);
            Set(k+3,ankle+new Vector2(.35f,-2.1f));
            var shoulder=upper+new Vector2(side*8,-.4f+side*.6f);
            var elbow=Pose(new Vector2(side*11,10+swing*3),new Vector2(side*13,6+swing*2),new Vector2(side*17,1+stride*3));
            var wrist=Pose(new Vector2(side*(11-forward*6),-1+forward*13),new Vector2(side*10,-3+swing*4),new Vector2(side*15,-10-stride*5));
            float raise=(j==1?w.reach:0)*(1-w.prone);
            elbow=Vector2.Lerp(elbow,upper+new Vector2(13,-6),raise);
            wrist=Vector2.Lerp(wrist,upper+new Vector2(4,-4),raise);
            Set(k+8,shoulder); Set(k+9,elbow); Set(k+10,wrist);
            Set(k+11,wrist+Vector2.Lerp(new Vector2(-side*forward,-2),new Vector2(-2,1),raise));
        }
        for(int i=0;i<15;i++)
        {
            byte state=body.Segment(i);
            if(w.status[i]!=state) { w.status[i]=state; dirty=true; }
        }
        byte alpha=body.Bleeding>0?(byte)(148+18*Mathf.Sin(now*6)): (byte)166;
        if(w.pulse!=alpha) { w.pulse=alpha; dirty=true; }
        if(dirty) w.SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        for(int i=0;i<12;i++)
        {
            int k=i+i/3;
            var a=points[k];
            var b=points[k+1];
            byte state=status[i];
            if(state==5) continue;
            if(state==6 || state==8) b=a+(b-a).normalized*3;
            float radius=i<6?(i%3==2?2.45f:3.2f):(i%3==2?2.1f:2.35f);
            Capsule(vh,a,b,radius,state);
        }
        Band(points[16]+Vector2.up*1.2f,3.8f,5.6f,status[12]);
        Band(points[17],4,5.5f,status[12]);
        Band(points[18],5,5.8f,status[13]);
        Capsule(vh,points[19]-Vector2.up,points[19]+Vector2.up,4.5f,status[14]);

        void Band(Vector2 c,float half,float r,byte state)
            => Capsule(vh,c-Vector2.right*half,c+Vector2.right*half,r,state);
    }

    // Two semicircles in clockwise order. Each capsule blends exactly once per pixel.
    static readonly Vector2[] rim=MakeRim();
    static Vector2[] MakeRim()
    {
        var arc=new Vector2[13];
        for(int i=0;i<arc.Length;i++)
        {
            float angle=Mathf.PI*i/12;
            arc[i]=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));
        }
        return arc;
    }

    void Capsule(VertexHelper vh,Vector2 a,Vector2 b,float radius,byte state)
    {
        Color32 color=state switch {
            1=>new Color32(255,173,38,140),
            2 or 4 or 8=>new Color32(255,41,41,166),
            3 or 6=>new Color32(255,41,41,pulse),
            7=>new Color32(115,209,225,164),
            _=>new Color32(224,230,230,97)};
        bool border=state==4 || state==8;
        var axis=(b-a).normalized;
        if(axis==Vector2.zero) axis=Vector2.up;
        var normal=new Vector2(-axis.y,axis.x);
        int start=vh.currentVertCount;
        int count=rim.Length*2;
        for(int i=0;i<count;i++)
        {
            var v=rim[i%rim.Length];
            bool front=i<rim.Length;
            Vector2 origin=front?b:a;
            var dir=(axis*v.x+normal*v.y)*(front?1:-1);
            vh.AddVert(origin+dir*radius,color,Vector2.zero);
            if(border) vh.AddVert(origin+dir*(radius+.57f),new Color32(255,255,255,235),Vector2.zero);
        }
        int step=border?2:1;
        for(int i=0;i<count;i++)
        {
            int v=start+i*step, next=start+(i+1)%count*step;
            if(i>0 && i<count-1) vh.AddTriangle(start,v,next);
            if(!border) continue;
            vh.AddTriangle(v,v+1,next);
            vh.AddTriangle(next,v+1,next+1);
        }
    }
}
