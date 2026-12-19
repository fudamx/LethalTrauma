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
        var upper=Pose(new Vector2(tilt,25+breath),new Vector2(0,18+breath),new Vector2(0,8+breath*.4f));
        Set(16,Vector2.zero);
        Set(17,upper*.39f);
        Set(18,upper);
        Set(19,upper+Vector2.up*8);
        for(int j=0;j<2;j++)
        {
            int k=j*4;
            int side=j*2-1;
            float stride=side*wave;
            float lift=Mathf.Clamp01(stride*.72f+(w.raw[k+2].y-w.raw[6-k].y)*1.6f);
            var hip=new Vector2(side*5,0);
            var knee=Pose(new Vector2(side*(5.6f+lift*2),-17+lift*6),
                new Vector2(side*10,-6+stride*2),new Vector2(side*12,-4+stride*3));
            var ankle=Pose(new Vector2(side*(6+lift),-35+lift*12),
                new Vector2(side*8,-21+lift*6),new Vector2(side*8,-12+stride*4));
            Set(k,hip); Set(k+1,knee); Set(k+2,ankle);
            Set(k+3,ankle+new Vector2(side*3,-2));
            k+=8;
            float hold=j==1?w.reach:0;
            float swing=Mathf.Clamp(-stride*.8f+(w.raw[k+2].z-w.raw[k].z)*.55f,-1,1);
            float raise=Mathf.Max(hold,Mathf.Clamp01((w.raw[k+2].y-w.raw[k].y+.25f)*2));
            var shoulder=upper+new Vector2(side*10,-1);
            var elbow=Pose(new Vector2(side*(12+Mathf.Abs(swing)*2),upper.y-13+swing*3+raise*3),
                new Vector2(side*14,7+swing*2),new Vector2(side*17,1+stride*3));
            var wrist=Pose(new Vector2(side*(12-raise*4),upper.y-23+swing*6+raise*16),
                new Vector2(side*10,-2+swing*3+raise*10),new Vector2(side*14,-10-stride*5));
            Set(k,shoulder); Set(k+1,elbow); Set(k+2,wrist);
            Set(k+3,wrist+new Vector2(side*2,-3));
        }
        for(int i=0;i<15;i++)
        {
            byte state=body.Segment(i);
            if(w.status[i]!=state) { w.status[i]=state; dirty=true; }
        }
        byte alpha=body.Bleeding>0?(byte)(205+50*Mathf.Sin(now*6)): (byte)255;
        if(w.pulse!=alpha) { w.pulse=alpha; dirty=true; }
        if(dirty) w.SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Vector2 shoulders=(points[8]+points[12])*.5f;
        Vector2 hips=(points[0]+points[4])*.5f;
        Vector2 previousEdge=default;
        for(int i=0;i<15;i++)
        {
            int k=i<12?i+i/3:16+i-12;
            var a=points[k];var b=points[k+1];
            byte state=status[i];
            if(state==5) continue;
            if(state==6 || state==8) b=a+(b-a).normalized*5;
            float radius=i==14?5:i==13?8:i==12?6:i<6?3.2f:2.6f;
            // Crawl IK spreads the shoulders wider than the torso. Anchor the
            // proximal joints to the trunk without changing the elbow or wrist.
            if(i==0 || i==3) a=Vector2.MoveTowards(hips,a,5);
            if(i==6 || i==9) a=Vector2.MoveTowards(shoulders,a,8);
            if(i==12) a=hips;
            if(i==13) b=shoulders;
            if(i==14)
            {
                Vector2 up=(shoulders-hips).normalized;
                if(up==Vector2.zero) up=Vector2.up;
                a=shoulders+up*2.7f;
                b=a+up*4+Vector2.ClampMagnitude(b-shoulders-up*6,.65f);
            }
            if(i<12 && i%3==2 && (b-a).sqrMagnitude<12) b=a+new Vector2(i%6<3?-3:3,-2);
            if(state==4 || state==8) SegmentMesh(vh,a,b,radius+1.15f,new Color32(255,255,255,255));
            Color32 color=state switch {
                1=>new Color32(255,176,32,255), 2 or 4 or 8=>new Color32(255,43,43,255),
                3 or 6=>new Color32(255,43,43,pulse),7=>new Color32(115,209,225,250),
                _=>new Color32(232,236,239,235)};
            if(i==12 || i==13)
            {
                var spine=(shoulders-hips).normalized;
                var side=new Vector2(-spine.y,spine.x);
                Quad(vh,a,b,side*6.8f,side*(i==13?7.3f:6.8f),color);
                continue;
            }
            if(i==14 || state==6 || state==8)
            {
                SegmentMesh(vh,a,b,radius,color);
                continue;
            }

            // Keep the 0.43.0 widths and chamfered ends. Translucent bones share
            // one edge at a joint, since overlapping caps produce bright dots.
            bool first=i%3==0, last=i%3==2;
            var axis=(b-a).normalized;
            var normal=new Vector2(-axis.y,axis.x);
            var start=first?normal*radius:previousEdge;
            var end=normal*(radius*.85f);
            if(!last)
            {
                var next=points[k+2];
                if(i%3==1 && (next-b).sqrMagnitude<12)
                    next=b+new Vector2(i%6<3?-3:3,-2);
                var bisector=(axis+(next-b).normalized).normalized;
                if(bisector!=Vector2.zero)
                    end=new Vector2(-bisector.y,bisector.x)*(radius*.9f/Mathf.Max(.78f,Vector2.Dot(axis,bisector)));
            }
            previousEdge=end;
            var cap=axis*(radius*.56f);
            if(first && i>=6)
                Quad(vh,a-cap,a,start*.58f,start,color);
            Quad(vh,a,b,start,end,color);
            if(last) Quad(vh,b,b+cap,end,normal*(radius*.5f),color);
        }
    }

    static void Quad(VertexHelper vh,Vector2 a,Vector2 b,Vector2 start,Vector2 end,Color32 color)
    {
        int v=vh.currentVertCount;
        vh.AddVert(a-start,color,Vector2.zero);
        vh.AddVert(b-end,color,Vector2.zero);
        vh.AddVert(b+end,color,Vector2.zero);
        vh.AddVert(a+start,color,Vector2.zero);
        vh.AddTriangle(v,v+1,v+2);
        vh.AddTriangle(v,v+2,v+3);
    }

    static void SegmentMesh(VertexHelper vh,Vector2 a,Vector2 b,float radius,Color32 color)
    {
        Vector2 d=(b-a).normalized;
        if(d==Vector2.zero) d=Vector2.up;
        Vector2 n=new Vector2(-d.y,d.x)*radius;
        d*=radius*.56f;
        int v=vh.currentVertCount;
        void Add(Vector2 p)=>vh.AddVert(p,color,Vector2.zero);
        Add(a-n*.58f-d); Add(a-n); Add(b-n*.85f); Add(b-n*.5f+d);
        Add(b+n*.5f+d); Add(b+n*.85f); Add(a+n); Add(a+n*.58f-d);
        for(int i=1;i<7;i++) vh.AddTriangle(v,v+i,v+i+1);
    }
}
