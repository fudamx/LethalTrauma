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
    float next;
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
        rect.localPosition=self.rectTransform.localPosition;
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
        var basis=player.transform.worldToLocalMatrix;
        for(int i=0;i<w.bones.Length;i++)
        {
            var bone=w.bones[i];
            if(!bone) { Close(); return; }
            Vector3 q=basis.MultiplyPoint3x4(bone.position);
            // Oblique projection keeps stride and reaching visible even from the front.
            Vector2 point=new Vector2(33*q.x+16*q.z,37*q.y-36+4*q.z);
            // Look down the spine when prone so the torso cannot cover the stumps.
            if(crawl)
            {
                point=new Vector2(45*q.x+6*q.z,29*q.y+22*q.z-10);
                if(i<8)
                {
                    point.x+=i<4?-2:2;
                    point.y=Mathf.Min(point.y,-8-9*(i%4));
                }
            }
            if((point-w.points[i]).sqrMagnitude>.065f) { w.points[i]=point; dirty=true; }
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
        for(int i=0;i<15;i++)
        {
            int k=i<12?i+i/3:16+i-12;
            var a=points[k];var b=points[k+1];
            byte state=status[i];
            if(state==5) continue;
            if(state==6 || state==8) b=a+Vector2.down*5;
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
                a=shoulders+up*10+Vector2.ClampMagnitude(b-shoulders-up*6,2);
                b=a+up*3;
            }
            if(i<12 && i%3==2 && (b-a).sqrMagnitude<12) b=a+new Vector2(i%6<3?-3:3,-2);
            if(state==4 || state==8) SegmentMesh(vh,a,b,radius+1.15f,new Color32(255,244,198,255));
            Color32 color=state switch {
                1=>new Color32(255,174,56,255), 2 or 4 or 8=>new Color32(255,43,43,255),
                3 or 6=>new Color32(255,43,43,pulse),7=>new Color32(115,209,225,250),
                _=>new Color32(232,236,239,235)};
            SegmentMesh(vh,a,b,radius,color);
        }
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
