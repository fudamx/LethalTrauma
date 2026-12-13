using System;
using System.Collections.Generic;
using UnityEngine;

namespace LethalTrauma;

// Keep the original material/UV vertices. Weld only for edge counting.
// Every connected opening uses a different, otherwise unreferenced vertex.
internal sealed class SuitEdges
{
    internal readonly int[] Faces;
    readonly List<(int centre,int[] rim)> loops=new();
    internal int Count=>loops.Count;

    internal SuitEdges(Vector3[] vertices,int[][] surfaces)
    {
        var weld=new Dictionary<(int,int,int),int>();
        var id=new int[vertices.Length];
        var used=new bool[id.Length];
        int Q(float x)=>(int)Math.Round(x*10000);
        for(int i=0;i<id.Length;i++)
        {
            var v=vertices[i];var k=(Q(v.x),Q(v.y),Q(v.z));
            if(!weld.TryGetValue(k,out int n)) weld[k]=n=i;
            id[i]=n;
        }
        var counts=new Dictionary<(int,int),(int count,int a,int b)>();
        void Edge(int a,int b)
        {
            used[a]=used[b]=true;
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
        void Link(int a,int b)
        {
            if(!links.TryGetValue(a,out var list)) links[a]=list=new List<int>();
            list.Add(b);
        }
        foreach(var e in counts.Values)
            if(e.count==1){Link(id[e.a],id[e.b]);Link(id[e.b],id[e.a]);}
        var visited=new HashSet<int>();
        var faces=new List<int>();
        int free=0;
        foreach(int start in links.Keys)
        {
            if(!visited.Add(start)) continue;
            var rim=new List<int>{start};
            for(int i=0;i<rim.Count;i++)
                foreach(var n in links[rim[i]]) if(visited.Add(n)) rim.Add(n);
            if(rim.Count<3) continue;
            while(free<used.Length && used[free]) free++;
            if(free==used.Length) break;
            // Canonical indices can belong to unused UV duplicates.
            var points=new List<int>();
            foreach(int x in rim)
                foreach(int y in links[x])
                    if(x<y)
                    {
                        var e=counts[(x,y)];
                        points.Add(e.a);points.Add(e.b);
                        faces.Add(e.a);faces.Add(e.b);faces.Add(free);
                        faces.Add(e.b);faces.Add(e.a);faces.Add(free);
                    }
            loops.Add((free++,points.ToArray()));
        }
        Faces=faces.ToArray();
    }

    internal void Close(IList<Vector3> vertices)
    {
        foreach(var loop in loops)
        {
            float x=0,y=0,z=0;
            foreach(int i in loop.rim)
            {
                var v=vertices[i];x+=v.x;y+=v.y;z+=v.z;
            }
            float n=loop.rim.Length;
            vertices[loop.centre]=new Vector3{x=x/n,y=y/n,z=z/n};
        }
    }
}
