using System.Collections.Generic;

namespace LethalTrauma;

internal static class GeometryIndex
{
    // Rebuild only when the suit or the visible leg set changes.
    internal static void Collect(int[][] indices,bool[] scratch,List<int> used)
    {
        used.Clear();
        System.Array.Clear(scratch,0,scratch.Length);
        foreach(var group in indices)
            foreach(int j in group)
                if(!scratch[j]) {scratch[j]=true;used.Add(j);}
    }
}
