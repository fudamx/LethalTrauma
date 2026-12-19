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
        for(int i=0;i<originals.Length;i++)
        {
            var group=groups[i];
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
            w.opacity[i]=group==null?-1:group.alpha;
            if(group==null) group=image.gameObject.AddComponent<CanvasGroup>();
            w.groups[i]=group;
            group.alpha=0;
        }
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
        var upper=Pose(new Vector2(lean,19),new Vector2(8,15),new Vector2(20,4));
        Set(16,Vector2.zero);
        Set(17,upper*.39f);
        Set(18,upper);
        Set(19,upper+Pose(new Vector2(1,11),new Vector2(4,10),new Vector2(9,6)));
        for(int j=0;j<2;j++)
        {
            int k=j*4;
            int side=j*2-1;
            float stride=side*wave;
            var hip=Pose(new Vector2(side*5,0),new Vector2(side*3,0),new Vector2(0,side*3));
            var knee=Pose(hip+Bone(k,15,-58,62),new Vector2(side*8+4+stride*4,-8),new Vector2(-13+stride*3,-4+side*5));
            var ankle=Pose(knee+Bone(k+1,14,-85,42),new Vector2(side*10+stride*6,-21),new Vector2(-26+stride*4,-7+side*5));
            Set(k,hip); Set(k+1,knee); Set(k+2,ankle);
            Set(k+3,ankle+Pose(new Vector2(side*3+2,-1),new Vector2(5,-1),new Vector2(-4,-2)));
            k+=8;
            var shoulder=upper+Pose(new Vector2(side*9,0),new Vector2(side*7,0),new Vector2(side*4,side*3));
            var elbow=Pose(shoulder+Bone(k,12,-95,95),new Vector2(side*13+6,3),new Vector2(12+side*7-stride*3,-5+side*2));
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

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        for(int pass=0;pass<15;pass++)
        {
            int i=pass<6?pass:pass<8?pass+6:pass<14?pass-2:14;
            int k=i<12?i+i/3:16+i-12;
            var a=points[k];var b=points[k+1];
            byte state=status[i];
            if(state==5) continue;
            if(state==6 || state==8) b=a+(b-a).normalized*4;
            float radius=i==14?7.5f:i==13?10:i==12?7:i<6?(i%3==2?3.5f:4.7f):3.7f;
            if(i==14) { a=b-Vector2.up; b+=Vector2.up; }
            if(state==4 || state==8) SegmentMesh(vh,a,b,radius+1.15f,new Color32(255,244,198,255));
            Color32 color=state switch {
                1=>new Color32(255,174,56,255), 2 or 4 or 8=>new Color32(255,43,43,255),
                3 or 6=>new Color32(255,43,43,pulse),7=>new Color32(115,209,225,250),
                _=>new Color32(232,236,239,255)};
            SegmentMesh(vh,a,b,radius,color);
            if(i==14) SegmentMesh(vh,a+new Vector2(-2,1),a+new Vector2(4,1),2.6f,new Color32(39,47,51,230));
        }
    }

    static void SegmentMesh(VertexHelper vh,Vector2 a,Vector2 b,float radius,Color32 color)
    {
        Vector2 d=(b-a).normalized;
        if(d==Vector2.zero) d=Vector2.up;
        Vector2 n=new Vector2(-d.y,d.x);
        int v=vh.currentVertCount;
        int steps=radius>6?10:6;
        for(int j=0;j<=steps;j++)
        {
            float angle=j*Mathf.PI/steps;
            Vector2 edge=radius*(n*Mathf.Cos(angle)+d*Mathf.Sin(angle));
            vh.AddVert(b+edge,color,Vector2.zero);
        }
        for(int j=0;j<=steps;j++)
        {
            float angle=j*Mathf.PI/steps;
            vh.AddVert(a-radius*(n*Mathf.Cos(angle)+d*Mathf.Sin(angle)),color,Vector2.zero);
        }
        for(int i=1;i<steps*2+1;i++) vh.AddTriangle(v,v+i,v+i+1);
    }
}
