using System;
namespace LethalTrauma;

internal static class ShopPrices
{
    internal static int[] Expand(int[]? previous,int oldItems,int items,int vehicles)
    {
        var result=new int[items+vehicles];
        Array.Fill(result,100);
        if(previous==null) return result;
        Array.Copy(previous,result,Math.Min(previous.Length,oldItems));
        if(previous.Length>oldItems)
            Array.Copy(previous,oldItems,result,items,Math.Min(vehicles,previous.Length-oldItems));
        return result;
    }
}
