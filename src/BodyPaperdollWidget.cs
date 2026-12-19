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
    float next,lastPose,phase,prone,duck;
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
        go.AddComponent<CanvasGroup>().alpha=.78f;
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
        rect.localPosition=new Vector3(center.x,center.y,self.rectTransform.localPosition.z);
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
        Vector2 Bone(int i,float length,float min,float max)
        {
            var d=w.raw[i+1]-w.raw[i];
            float a=Mathf.Clamp(Mathf.Atan2(d.x+.72f*d.z,-d.y)*Mathf.Rad2Deg,min,max)*Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a),-Mathf.Cos(a))*length;
        }
        float lean=Mathf.Clamp((w.raw[18].z-w.raw[16].z)*8,-3,4);
        var upper=Pose(new Vector2(lean,19),new Vector2(8,15),new Vector2(20,2));
        Set(16,Vector2.zero);
        Set(17,upper*.39f);
        Set(18,upper);
        Set(19,upper+Pose(new Vector2(0,8),new Vector2(4,8),new Vector2(8,4)));
        for(int j=0;j<2;j++)
        {
            int k=j*4;
            int side=j*2-1;
            float stride=side*wave;
            var hip=Pose(new Vector2(side*4.3f,.45f),new Vector2(side*3,0),new Vector2(0,side*3));
            var knee=Pose(hip+Bone(k,15,-58,62),new Vector2(side*8+4+stride*4,-8),new Vector2(-13+stride*3,-4+side*5));
            var ankle=Pose(knee+Bone(k+1,14,-85,42),new Vector2(side*10+stride*6,-21),new Vector2(-26+stride*4,-7+side*5));
            Set(k,hip); Set(k+1,knee); Set(k+2,ankle);
            Set(k+3,ankle+Pose(new Vector2(side*3+2,-1),new Vector2(5,-1),new Vector2(-4,-2)));
            k+=8;
            var shoulder=upper+Pose(new Vector2(side*10,-1),new Vector2(side*7,0),new Vector2(side*4,side*3));
            var elbow=Pose(shoulder+Bone(k,12,-85,85),new Vector2(side*13+6,3),new Vector2(12+side*7-stride*3,-5+side*2));
            var wrist=Pose(elbow+Bone(k+1,10,-125,135),new Vector2(side*10+12+stride*3,-4),new Vector2(17+side*10-stride*5,-12));
            Set(k,shoulder); Set(k+1,elbow); Set(k+2,wrist);
            Set(k+3,wrist+Pose(Bone(k+2,3,-135,135),new Vector2(2,-2),new Vector2(3,0)));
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

    Color32 Tint(int i) => status[i] switch {
        1=>new Color32(255,159,28,255),
        2 or 4 or 8=>new Color32(255,43,43,255),
        3 or 6=>new Color32(255,43,43,pulse),
        7=>new Color32(115,209,225,255),
        _=>new Color32(236,239,241,255)};

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        var up=points[18].normalized;
        var right=new Vector2(up.y,-up.x);
        var shoulder=points[18];
        var waist=points[17];
        var chest=Tint(13);
        // The narrow edge of the oxygen cylinder follows the spine.
        Strip(vh,waist-right*8.6f,shoulder-right*10.4f,right*1.45f,right*1.45f,new Color32(174,184,190,255));
        Strip(vh,points[16],waist,right*8.6f,right*6.7f,Tint(12));
        Strip(vh,waist,shoulder,right*6.7f,right*8.6f,chest);
        Strip(vh,shoulder,shoulder+up*3.4f,right*8.6f,right*6.6f,chest);
        for(int limb=0;limb<4;limb++) LimbStrip(vh,limb);
        var head=points[19];
        var axis=Vector2.Lerp(Vector2.up,(head-shoulder).normalized,.48f).normalized;
        var side=new Vector2(axis.y,-axis.x);
        Oval(vh,head,side*6.6f,axis*6.7f,Tint(14));
        Oval(vh,head+side*.65f,side*5.2f,axis*2.35f,new Color32(48,57,65,240));
    }

    static Vector2 Across(Vector2 d) => new Vector2(-d.y,d.x).normalized;

    // Share a bevel across both bones instead of stacking translucent end caps.
    void LimbStrip(VertexHelper vh,int limb)
    {
        int start=limb*4;
        bool leg=limb<2;
        Vector2 edge=Across(points[start+1]-points[start])*(leg?4.25f:3.85f);
        for(int j=0;j<3;j++)
        {
            int k=start+j,i=limb*3+j;
            byte state=status[i];
            if(state==5) return;
            var a=points[k];
            var b=points[k+1];
            if(j==0 && !leg)
            {
                // Begin each sleeve on the side seam of the jacket.
                var up=points[18].normalized;
                var side=new Vector2(up.y,-up.x)*(limb==2?-1:1);
                var high=points[18]+side*8.6f;
                var low=Vector2.Lerp(high,points[17]+side*6.7f,.63f);
                var outer=high+side*4.1f-up*2.7f;
                var v=vh.currentVertCount;
                vh.AddVert(high,Tint(i),Vector2.zero);
                vh.AddVert(low,Tint(i),Vector2.zero);
                vh.AddVert(outer,Tint(i),Vector2.zero);
                vh.AddTriangle(v,v+1,v+2);
                a=(low+outer)*.5f;
                edge=(outer-low)*.5f;
                if(Vector2.Dot(edge,Across(b-a))<0) edge=-edge;
            }
            var n=Across(b-a);
            var join=j==2?n:(n+Across(points[k+2]-b)).normalized;
            float radius=leg?(j==0?3.5f:j==1?3.1f:2.2f):(j==0?2.95f:j==1?2.35f:1.75f);
            var end=join*(radius/Mathf.Max(.76f,Vector2.Dot(n,join)));
            if(state==6 || state==8)
            {
                b=a+(b-a).normalized*4;
                end=n*radius;
            }
            if(j==2) b+=(b-a).normalized*1.6f;
            if(state==4 || state==8)
                Strip(vh,a,b,edge+edge.normalized,end+end.normalized,new Color32(255,244,198,255));
            Strip(vh,a,b,edge,end,Tint(i));
            edge=end;
        }
    }

    static void Strip(VertexHelper vh,Vector2 a,Vector2 b,Vector2 x,Vector2 y,Color32 tint)
    {
        int v=vh.currentVertCount;
        vh.AddVert(a-x,tint,Vector2.zero);
        vh.AddVert(a+x,tint,Vector2.zero);
        vh.AddVert(b+y,tint,Vector2.zero);
        vh.AddVert(b-y,tint,Vector2.zero);
        vh.AddTriangle(v,v+1,v+2);
        vh.AddTriangle(v,v+2,v+3);
    }

    static void Oval(VertexHelper vh,Vector2 center,Vector2 x,Vector2 y,Color32 tint)
    {
        int v=vh.currentVertCount;
        const int steps=20;
        for(int i=0;i<steps;i++)
        {
            float angle=i*(Mathf.PI*2/steps);
            vh.AddVert(center+x*Mathf.Cos(angle)+y*Mathf.Sin(angle),tint,Vector2.zero);
            if(i>=2) vh.AddTriangle(v,v+i,v+i-1);
        }
    }
}
