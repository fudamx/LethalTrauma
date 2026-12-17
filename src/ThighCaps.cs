using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace LethalTrauma;

// Separate live rim and GPU mesh for each thigh. Draw in bone space so the
// local camera copy can use the same attachment without an extra renderer.
internal sealed class ThighCaps
{
    sealed class Section
    {
        internal readonly Transform thigh,shin;
        internal readonly Mesh mesh=new Mesh();
        readonly int[]? rim;
        readonly SuitEdges outline=new SuitEdges();
        readonly CapGeometry surface=new();
        readonly List<Vector3> points=new();
        readonly List<Vector2> uv=new();
        internal Section(Transform thigh,Transform shin,SuitEdges.Boundary? boundary)
        {
            this.thigh=thigh;this.shin=shin;rim=boundary?.Rim;
            mesh.name="LT "+thigh.name;
            mesh.MarkDynamic();
            int n=rim?.Length??24;
            var ids=new int[n];
            var circle=new Vector3[n];
            for(int i=0;i<n;i++)
            {
                ids[i]=i;
                float angle=2*Mathf.PI*i/n;
                circle[i]=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
            }
            var shape=new SuitEdges.Boundary(ids,circle);
            if(boundary!=null) boundary.Arc.CopyTo(shape.Arc,0);
            outline.Loops.Add(shape);
        }
        readonly List<Vector3> previous=new();
        internal void Draw(List<Vector3> vertices,Matrix4x4 matrix,Material material,int layer,Camera? camera)
        {
            if(thigh==null || shin==null) return;
            points.Clear();uv.Clear();
            var local=thigh.worldToLocalMatrix*matrix;
            if(rim!=null)
                foreach(int i in rim) points.Add(local.MultiplyPoint3x4(vertices[i]));
            else
            {
                // Some low-detail suits have open chains instead of closed rims.
                var axis=shin.position-thigh.position;
                var centre=thigh.position+axis*MotionRules.ThighCut;
                var rotation=Quaternion.LookRotation(axis,thigh.forward);
                for(int i=0;i<24;i++)
                {
                    float angle=2*Mathf.PI*i/24;
                    var radial=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
                    points.Add(thigh.InverseTransformPoint(centre+rotation*radial*(axis.magnitude*.23f)));
                }
            }
            bool changed=previous.Count!=points.Count;
            for(int i=0;!changed && i<points.Count;i++) changed=(previous[i]-points[i]).sqrMagnitude>1e-10f;
            if(changed)
            {
                previous.Clear();previous.AddRange(points);
                for(int i=0;i<points.Count;i++) uv.Add(Vector2.zero);
                surface.Append(points,uv,outline);
                mesh.SetVertices(points);mesh.SetUVs(0,uv);
                mesh.SetTriangles(surface.Triangles,0);
                mesh.RecalculateNormals();
            }
            Graphics.DrawMesh(mesh,thigh.localToWorldMatrix,material,layer,camera,0,null,ShadowCastingMode.Off,true);
        }
    }

    readonly List<Section> sections=new();
    readonly List<Vector3> vertices=new();
    internal void Bind(SkinnedMeshRenderer skin,Report lost,SuitEdges seams,Vector3[] baked)
    {
        Clear();
        if((lost&Report.LostLegs)==0) return;
        var bones=skin.bones;
        foreach(bool left in new[]{true,false})
        {
            if((lost&(left?Report.LostLeftLeg:Report.LostRightLeg))==0) continue;
            var thigh=System.Array.Find(bones,t=>t!=null && t.name==(left?"thigh.L":"thigh.R"));
            var shin=thigh==null?null:thigh.Find(left?"shin.L":"shin.R");
            if(thigh==null || shin==null) continue;
            var centre=Vector3.Lerp(thigh.position,shin.position,MotionRules.ThighCut);
            var length=skin.transform.InverseTransformVector(shin.position-thigh.position).magnitude;
            var selected=seams.TakeNearest(baked,skin.transform.InverseTransformPoint(centre),length*.35f);
            sections.Add(new Section(thigh,shin,selected));
        }
    }
    internal void Draw(Mesh body,Matrix4x4 matrix,int layer,Camera? camera)
    {
        if(sections.Count==0) return;
        var material=BloodArt.Cap();
        if(material==null) return;
        body.GetVertices(vertices);
        foreach(var section in sections) section.Draw(vertices,matrix,material,layer,camera);
    }
    internal void Clear()
    {
        foreach(var section in sections) Object.Destroy(section.mesh);
        sections.Clear();
    }
}
