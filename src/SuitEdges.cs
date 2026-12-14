using System;
using System.Collections.Generic;
using UnityEngine;
using V=System.Numerics.Vector3;

namespace LethalTrauma;

// Weld only for edge counting. Keep a live, referenced vertex on each
// boundary, including the case where a UV duplicate was cut away.
internal sealed class SuitEdges
{
    internal sealed class Boundary
    {
        internal readonly int[] Rim;
        internal readonly float[] Arc;
        internal Boundary(int[] rim,Vector3[] points)
        {
            Rim=rim;
            Arc=new float[rim.Length+1];
            for(int i=0;i<rim.Length;i++)
            {
                var a=points[rim[i]];var b=points[rim[(i+1)%rim.Length]];
                Arc[i+1]=Arc[i]+new V(a.x-b.x,a.y-b.y,a.z-b.z).Length();
            }
            for(int i=1;i<=rim.Length;i++) Arc[i]/=Arc[rim.Length];
        }
    }
    internal readonly List<Boundary> Loops=new();
    internal int Count=>Loops.Count;

    internal Boundary? TakeNearest(Vector3[] vertices,Vector3 centre,float maxDistance)
    {
        float best=maxDistance*maxDistance;
        Boundary? selected=null;
        foreach(var loop in Loops)
        {
            var sum=V.Zero;
            foreach(int i in loop.Rim)
            {
                var point=vertices[i];
                sum+=new V(point.x,point.y,point.z);
            }
            float distance=V.DistanceSquared(sum/loop.Rim.Length,new V(centre.x,centre.y,centre.z));
            if(distance<best){best=distance;selected=loop;}
        }
        if(selected!=null) Loops.Remove(selected);
        return selected;
    }

    internal SuitEdges() {}
    internal SuitEdges(Vector3[] vertices,int[][] surfaces,bool[]? cuts=null)
    {
        var weld=new Dictionary<(int,int,int),int>();
        var id=new int[vertices.Length];
        int Q(float x)=>(int)Math.Round(x*10000);
        for(int i=0;i<id.Length;i++)
        {
            var v=vertices[i];var k=(Q(v.x),Q(v.y),Q(v.z));
            if(!weld.TryGetValue(k,out int n)) weld[k]=n=i;
            id[i]=n;
        }
        // Openings already present in the suit (visor, collar, cuffs) must
        // not acquire a cap just because another limb was removed.
        var touched=new bool[id.Length];
        for(int i=0;i<id.Length;i++)
            if(cuts==null || cuts[i]) touched[id[i]]=true;
        var counts=new Dictionary<(int,int),(int count,int a,int b)>();
        void Edge(int a,int b)
        {
            int x=id[a],y=id[b];
            if(x==y) return;
            var key=x<y?(x,y):(y,x);
            counts.TryGetValue(key,out var old);
            counts[key]=(old.count+1,a,b);
        }
        foreach(var tris in surfaces)
            for(int i=0;i<tris.Length;i+=3)
            {
                Edge(tris[i],tris[i+1]);Edge(tris[i+1],tris[i+2]);Edge(tris[i+2],tris[i]);
            }
        var links=new Dictionary<int,List<int>>();
        var source=new Dictionary<int,int>();
        void Link(int a,int b)
        {
            source[id[a]]=a;
            if(!links.TryGetValue(id[a],out var list)) links[id[a]]=list=new List<int>();
            list.Add(id[b]);
        }
        foreach(var e in counts.Values)
            if(e.count==1){Link(e.a,e.b);Link(e.b,e.a);}

        // Follow each closed contour in order, opposite the suit winding.
        // Never bridge open chains or join two separate stumps at a fork.
        var visited=new HashSet<int>();
        foreach(var edge in counts.Values)
        {
            int start=id[edge.b];
            if(edge.count!=1 || visited.Contains(start)) continue;
            var rim=new List<int>();
            bool cut=false;
            int current=start,next=id[edge.a];
            while(visited.Add(current) && links[current].Count==2)
            {
                cut|=touched[current];
                rim.Add(source[current]);
                int previous=current;
                current=next;
                if(current==start || links[current].Count!=2) break;
                var adjacent=links[current];
                next=adjacent[0]==previous?adjacent[1]:adjacent[0];
            }
            if(cut && current==start && rim.Count>=3) Loops.Add(new Boundary(rim.ToArray(),vertices));
        }
    }
}

// One shared centre, four smooth rings and a strip joining the irregular
// suit boundary. All data is in mesh space, with one continuous planar UV disk.
internal sealed class CapGeometry
{
    internal const int Segments=32,Rings=4;
    internal readonly List<int> Triangles=new();
    static readonly float[] radii={.14f,.26f,.53f,.78f};
    static readonly float[] heights={-.045f,.025f,.14f,.095f};
    static readonly (float x,float y)[] circle=MakeCircle();
    static (float,float)[] MakeCircle()
    {
        var result=new (float,float)[Segments];
        for(int i=0;i<Segments;i++)
        {
            float a=2*MathF.PI*i/Segments;
            result[i]=(MathF.Cos(a),MathF.Sin(a));
        }
        return result;
    }

    void Triangle(int a,int b,int c)
    {
        Triangles.Add(a);Triangles.Add(b);Triangles.Add(c);
    }

    internal void Append(List<Vector3> vertices,List<Vector2> uv,SuitEdges seams)
    {
        Triangles.Clear();
        foreach(var loop in seams.Loops)
        {
            var rim=loop.Rim;
            var distance=loop.Arc;
            int n=rim.Length;
            V Point(int i)
            {
                var p=vertices[rim[i%n]];
                return new V(p.x,p.y,p.z);
            }
            float perimeter=0;
            V centre=V.Zero;
            for(int i=0;i<n;i++)
            {
                V a=Point(i),b=Point(i+1);
                float length=V.Distance(a,b);
                centre+=(a+b)*(.5f*length);
                perimeter+=length;
            }
            if(perimeter<1e-5f) continue;
            centre/=perimeter;
            V normal=V.Zero;
            for(int i=0;i<n;i++)
                normal+=V.Cross(Point(i)-centre,Point(i+1)-centre);
            if(normal.LengthSquared()<1e-16f) continue;
            normal=V.Normalize(normal);
            float scale=perimeter/(2*MathF.PI);
            void Add(V p,float u,float v)
            {
                vertices.Add(new Vector3{x=p.X,y=p.Y,z=p.Z});
                uv.Add(new Vector2{x=.5f+.49f*u,y=.5f+.49f*v});
            }
            int core=vertices.Count;
            Add(centre-normal*(.07f*scale),0,0);
            for(int ring=0;ring<Rings;ring++)
            {
                int start=vertices.Count,edge=0;
                for(int i=0;i<Segments;i++)
                {
                    float d=(float)i/Segments;
                    while(edge<n-1 && distance[edge+1]<d) edge++;
                    float t=(d-distance[edge])/Math.Max(1e-8f,distance[edge+1]-distance[edge]);
                    var ray=V.Lerp(Point(edge),Point(edge+1),t)-centre;
                    float r=radii[ring];
                    var (x,y)=circle[i];
                    // Smooth the polygon towards the core, retaining the actual
                    // opening shape at the outer edge even on a bent sleeve.
                    V flat=ray-normal*V.Dot(ray,normal);
                    float radius=flat.Length();
                    V rounded=radius>1e-6f?flat*Math.Min(1.14f,scale/radius):flat;
                    float bulge=heights[ring]*(1+.12f*circle[(i*5)%Segments].y);
                    Add(centre+V.Lerp(rounded,ray,r*r)*r+normal*(scale*bulge),r*x,r*y);
                    int a=start+i,b=start+(i+1)%Segments;
                    if(ring==0) Triangle(core,a,b);
                    else
                    {
                        Triangle(a-Segments,a,b);
                        Triangle(a-Segments,b,b-Segments);
                    }
                }
            }
            // Split long boundary edges at ring samples. Retain every original
            // corner so the strip meets the suit exactly, without folded UVs
            // on triangular and low resolution openings.
            int inner=vertices.Count-Segments,outer=vertices.Count;
            Add(Point(0),1,0);
            int corner=1,previous=outer;
            for(int i=1;i<=Segments;i++)
            {
                float d=(float)i/Segments;
                int a=inner+i-1,b=inner+i%Segments;
                while(corner<n && distance[corner]<d-1e-6f)
                {
                    float angle=2*MathF.PI*distance[corner];
                    Add(Point(corner),MathF.Cos(angle),MathF.Sin(angle));
                    Triangle(a,previous,vertices.Count-1);
                    previous=vertices.Count-1;
                    corner++;
                }
                int next=outer;
                if(i<Segments)
                {
                    float t=(d-distance[corner-1])/Math.Max(1e-8f,distance[corner]-distance[corner-1]);
                    var (x,y)=circle[i];
                    next=vertices.Count;
                    Add(V.Lerp(Point(corner-1),Point(corner),Math.Clamp(t,0,1)),x,y);
                    if(corner<n && distance[corner]<=d+1e-6f) corner++;
                }
                Triangle(a,previous,next);
                Triangle(a,next,b);
                previous=next;
            }
        }
    }
}
