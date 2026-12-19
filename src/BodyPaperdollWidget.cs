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
    const float Scale=36f;
    static readonly Matrix4x4 View=Matrix4x4.Rotate(Quaternion.Euler(0,14,0));
    readonly float[] minimum=new float[20];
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
        // Bind matrices give stable lengths even if the widget starts in a folded pose.
        var bind=mesh.sharedMesh ? mesh.sharedMesh.bindposes : System.Array.Empty<Matrix4x4>();
        int pelvis=System.Array.IndexOf(rig,w.bones[16]);
        for(int i=0;i<20;i++)
        {
            int index=System.Array.IndexOf(rig,w.bones[i]);
            w.raw[i]=bind.Length==rig.Length
                ? bind[pelvis].MultiplyPoint3x4(bind[index].inverse.MultiplyPoint3x4(Vector3.zero))
                : w.bones[16].InverseTransformPoint(w.bones[i].position);
            if(i%4!=0) w.minimum[i]=(w.raw[i]-w.raw[i-1]).magnitude*Scale*.35f;
        }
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
        var pelvis=w.bones[16];
        if(!pelvis) { Close(); return; }
        var projection=View*pelvis.worldToLocalMatrix;
        for(int i=0;i<20;i++)
        {
            var bone=w.bones[i];
            if(!bone) { Close(); return; }
            // Orthographic XY already shortens a segment in proportion to its depth.
            w.raw[i]=i==16?Vector3.zero:projection.MultiplyPoint3x4(bone.position)*Scale;
            Vector2 point=w.raw[i];
            if(i%4!=0)
            {
                Vector2 delta=w.raw[i]-w.raw[i-1];
                float min=w.minimum[i];
                if(delta.sqrMagnitude<min*min)
                {
                    Vector2 prior=w.points[i]-w.points[i-1];
                    if(prior.sqrMagnitude<.001f) prior=i>16?Vector2.up:Vector2.down;
                    if(delta.sqrMagnitude<.01f) delta=prior;
                    // Ease through the depth axis instead of flipping the cap in one frame.
                    float turn=Vector2.SignedAngle(prior,delta);
                    if(Mathf.Abs(turn)>40)
                        delta=Quaternion.Euler(0,0,Mathf.Clamp(turn,-40,40))*prior;
                    delta=delta.normalized*min;
                }
                point=w.points[i-1]+delta;
            }
            if((point-w.points[i]).sqrMagnitude<.01f) continue;
            w.points[i]=point;
            dirty=true;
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
        Band(points[16],3.8f,5.6f,status[12]);
        Band(points[17],4,5.5f,status[12]);
        Band(points[18]+(points[18]-points[17]).normalized*1.4f,5,5.8f,status[13]);
        var headAxis=(points[19]-points[18]).normalized;
        Capsule(vh,points[19]+headAxis*2,points[19]+headAxis*4,4.5f,status[14]);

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
            1=>new Color32(255,176,32,140),
            2 or 4 or 8=>new Color32(255,43,43,166),
            3 or 6=>new Color32(255,43,43,pulse),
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
