using UnityEngine;
using Object=UnityEngine.Object;

namespace LethalTrauma;

// Keep the original UVs of the sleeve/trouser triangles. Only the cap
// triangles use the separate centre-to-edge coordinate system.
internal sealed class CapSurface
{
    readonly System.Collections.Generic.List<Vector2> uv=new();
    readonly System.Collections.Generic.List<Vector3> normals=new();
    readonly System.Collections.Generic.List<Vector3> vertices=new();
    readonly System.Collections.Generic.List<int> triangles=new();
    internal void Apply(Mesh mesh,int[] faces,int sub)
    {
        mesh.GetVertices(vertices);mesh.GetNormals(normals);mesh.GetUVs(0,uv);
        while(uv.Count<vertices.Count) uv.Add(Vector2.zero);
        while(normals.Count<vertices.Count) normals.Add(Vector3.up);
        triangles.Clear();
        for(int i=0;i<faces.Length;i+=3)
        {
            var a=vertices[faces[i]];var b=vertices[faces[i+1]];var c=vertices[faces[i+2]];
            var n=Vector3.Cross(b-a,c-a).normalized;
            int k=vertices.Count;
            vertices.Add(a);vertices.Add(b);vertices.Add(c);
            normals.Add(n);normals.Add(n);normals.Add(n);
            uv.Add(new Vector2(1,0));uv.Add(new Vector2(1,1));uv.Add(new Vector2(0,.5f));
            triangles.Add(k);triangles.Add(k+1);triangles.Add(k+2);
        }
        mesh.SetVertices(vertices);mesh.SetNormals(normals);mesh.SetUVs(0,uv);
        mesh.SetTriangles(triangles,sub,false);
    }
}

internal static class BloodArt
{
    static Texture2D? tissue;
    static Material? section;
    static Color32? tint;
    internal static Color32 Tint
    {
        get
        {
            if(tint.HasValue) return tint.Value;
            var p=GameNetworkManager.Instance?.localPlayerController;
            if(p!=null && p.bloodParticle!=null)
            {
                var value=p.bloodParticle.main.startColor.Evaluate(.5f);
                if(value.r>value.g*1.35f && value.r>value.b*1.35f) tint=value;
            }
            var prefab=StartOfRound.Instance?.playerBloodPrefab;
            if(!tint.HasValue && prefab!=null)
            {
                foreach(var renderer in prefab.GetComponentsInChildren<Renderer>(true))
                {
                    var mat=renderer.sharedMaterial;
                    if(mat==null) continue;
                    foreach(string name in new[]{"_BaseColor","_Color","_UnlitColor"})
                    {
                        if(!mat.HasProperty(name)) continue;
                        var value=mat.GetColor(name);
                        if(value.r>value.g*1.35f && value.r>value.b*1.35f) {tint=value;break;}
                    }
                    if(tint.HasValue) break;
                }
            }
            return tint??=new Color32(141,18,16,255);
        }
    }
    internal static int Shade(float strength)
    {
        var c=Tint;
        return ((int)(Mathf.Max(222,c.r)*strength)<<16)|((int)(Mathf.Min(12,c.g)*strength)<<8)|(int)(Mathf.Min(19,c.b)*strength);
    }
    internal static Material? Cap()
    {
        if(section!=null) return section;
        var white=World.Surface(0xffffff);
        if(white==null) return null;
        section=new Material(white);
        const int n=256;
        tissue=new Texture2D(n,n,TextureFormat.RGBA32,true){wrapMode=TextureWrapMode.Clamp};
        var pixels=new Color32[n*n];
        for(int y=0;y<n;y++) for(int x=0;x<n;x++)
        {
            float u=x/255f,v=y/255f;
            float noise=Mathf.PerlinNoise(u*19,v*13);
            float r=u+.044f*(noise-.5f);
            Color flesh=Color.Lerp(new Color32(70,9,12,255),new Color32(197,57,51,255),noise);
            if(r<.25f) flesh=r<.105f?new Color32(112,38,27,255):new Color32(235,207,161,255);
            if(r>.93f) flesh=new Color32(69,29,20,255);
            pixels[y*n+x]=flesh*(.77f+.3f*Mathf.PerlinNoise(u*91,v*47));
        }
        tissue.SetPixels32(pixels);tissue.Apply(true,true);
        foreach(string name in new[]{"_BaseColorMap","_UnlitColorMap","_MainTex"})
            if(section.HasProperty(name)) section.SetTexture(name,tissue);
        return section;
    }
    internal static void Clear()
    {
        if(section!=null) Object.Destroy(section);
        if(tissue!=null) Object.Destroy(tissue);
        tint=null;
    }
}

// A second dynamic body drives the distal portion of the original suit mesh.
// Clients reproduce the hinge angle from the host's motion sample.
internal sealed class JointMotion
{
    readonly Mesh mesh;
    readonly Vector3[] rest,pose;
    readonly float[] weights;
    readonly Vector3 pivot,axis;
    readonly Rigidbody? child;
    readonly HingeJoint? hinge;
    readonly float born=Time.time;
    internal JointMotion(Mesh mesh,Rigidbody parent,CapsuleCollider main,Vector3 socket,bool server)
    {
        this.mesh=mesh;rest=mesh.vertices;pose=(Vector3[])rest.Clone();
        var end=socket;
        foreach(var v in rest) if(v.sqrMagnitude>0 && (v-socket).sqrMagnitude>(end-socket).sqrMagnitude) end=v;
        var dir=(end-socket).normalized;
        pivot=Vector3.Lerp(socket,end,.5f);
        axis=Vector3.Cross(dir,Mathf.Abs(dir.y)>.9f?Vector3.right:Vector3.up).normalized;
        weights=new float[rest.Length];
        for(int i=0;i<rest.Length;i++) if(rest[i].sqrMagnitude>0)
            weights[i]=Mathf.SmoothStep(0,1,Mathf.InverseLerp(-.06f,.06f,Vector3.Dot(rest[i]-pivot,dir)));
        if(!server) return;
        main.center=(socket+pivot)*.5f;main.height=Mathf.Max(.18f,(pivot-socket).magnitude+.055f);
        var go=new GameObject("LT distal joint");
        go.transform.SetPositionAndRotation(parent.transform.TransformPoint((pivot+end)*.5f),
            Quaternion.FromToRotation(Vector3.up,parent.transform.TransformDirection(dir)));
        var col=go.AddComponent<CapsuleCollider>();
        col.radius=main.radius*.84f;col.height=Mathf.Max(col.radius*2,(end-pivot).magnitude+.05f);
        col.sharedMaterial=main.sharedMaterial;
        foreach(var p in StartOfRound.Instance.allPlayerScripts)
            if(p!=null && p.thisController!=null) Physics.IgnoreCollision(col,p.thisController);
        child=go.AddComponent<Rigidbody>();child.mass=parent.mass*.38f;
        child.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
        child.velocity=parent.GetPointVelocity(child.position);child.angularVelocity=parent.angularVelocity;
        hinge=go.AddComponent<HingeJoint>();hinge.connectedBody=parent;
        hinge.autoConfigureConnectedAnchor=false;hinge.connectedAnchor=pivot;
        hinge.anchor=go.transform.InverseTransformPoint(parent.transform.TransformPoint(pivot));
        hinge.axis=go.transform.InverseTransformDirection(parent.transform.TransformDirection(axis));
        hinge.limits=new JointLimits{min=-32,max=54};hinge.useLimits=true;
        hinge.spring=new JointSpring{spring=6,damper=.65f};hinge.useSpring=true;
    }
    internal int Step(Vector3 shift)
    {
        if(child==null || hinge==null) return 0;
        if(shift.sqrMagnitude>0) child.position+=shift;
        float age=Time.time-born;
        if(age<.75f) child.AddTorque(child.transform.TransformDirection(hinge.axis)*
            (Mathf.Sin(age*38)*Mathf.Exp(-age*5)*22*Time.deltaTime),ForceMode.Impulse);
        int angle=Mathf.RoundToInt(hinge.angle*10);
        Bend(angle);
        return angle;
    }
    internal void Bend(int angle)
    {
        var q=Quaternion.AngleAxis(angle*.1f,axis);
        for(int i=0;i<rest.Length;i++) if(weights[i]>0)
            pose[i]=Vector3.Lerp(rest[i],pivot+q*(rest[i]-pivot),weights[i]);
        mesh.vertices=pose;mesh.RecalculateBounds();
    }
    internal void End()
    {
        if(child!=null) Object.Destroy(child.gameObject);
        if(mesh!=null){mesh.vertices=rest;mesh.RecalculateBounds();}
    }
}
