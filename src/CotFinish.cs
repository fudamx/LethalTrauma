using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace LethalTrauma;

internal static class CotFinish
{
    static byte Byte(float f)=>(byte)Mathf.Clamp(f*255+.5f,0,255);
    static Color32 ColorOf(int rgb)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);

    // One immutable set per shared finish on the ship prefab, never per frame.
    static void Map(Material mat,string property,int w,int h,Color32[] pixels,bool linear)
    {
        var texture=new Texture2D(w,h,TextureFormat.RGBA32,true,linear)
        {
            name=mat.name+" "+property,wrapMode=TextureWrapMode.Clamp,
            filterMode=FilterMode.Trilinear,anisoLevel=4
        };
        texture.SetPixels32(pixels);
        texture.Apply(true,true);
        mat.SetTexture(property,texture);
    }

    internal static void Apply(Material mat,int rgb,CotSurface kind,bool light,bool rubber)
    {
        if(rgb<0)
        {
            var print=CotPrint.Draw(rgb);
            Map(mat,"_BaseColorMap",print.width,print.height,System.Array.ConvertAll(print.pixels,ColorOf),false);
            mat.SetColor("_BaseColor",Color.white);
            mat.SetFloat("_Smoothness",.27f);
        }
        else if(kind==CotSurface.Plain)
        {
            Color color=ColorOf(rgb);
            mat.SetColor("_BaseColor",color);
            mat.SetFloat("_Smoothness",rubber?.14f:.36f);
            if(light)
            {
                mat.SetColor("_EmissiveColor",color.linear*6);
                mat.SetColor("_EmissiveColorLDR",color);
            }
            return;
        }
        else
        {
            int n=kind==CotSurface.Vinyl?512:kind==CotSurface.Film?128:256;
            var color=new Color32[n*n];
            var mask=new Color32[n*n];
            var normal=new Color32[n*n];
            var height=new float[n*n];
            for(int i=0;i<height.Length;i++)
            {
                var p=CotPattern.Sample(kind,rgb,i%n,i/n,n);
                color[i]=ColorOf(p.albedo);
                if(kind==CotSurface.Film)
                {
                    // More opaque crimped plastic above the fill line and along the welds.
                    float u=(i%n+.5f)/n,v=(i/n+.5f)/n;
                    float weld=Mathf.Clamp01((v-.77f)*14)+Mathf.Clamp01((.12f-v)*10);
                    if(Mathf.Abs(u-.5f)<.014f || u<.014f || u>.986f) weld=1;
                    color[i].a=Byte(.31f+.69f*weld);
                }
                height[i]=p.height;
                // HDRP packs metallic, occlusion, detail mask and smoothness.
                mask[i]=new Color32(Byte(p.metal),Byte(p.ao),0,Byte(p.smooth));
            }
            for(int i=0;i<height.Length;i++)
            {
                float dx=i%n==0 || i%n==n-1?0:height[i-1]-height[i+1];
                float dy=i<n || i>=height.Length-n?0:height[i-n]-height[i+n];
                var v=new Vector3(dx,dy,1).normalized;
                normal[i]=new Color32(Byte(.5f+.5f*v.x),Byte(.5f+.5f*v.y),Byte(.5f+.5f*v.z),255);
            }
            Map(mat,"_BaseColorMap",n,n,color,false);
            Map(mat,"_NormalMap",n,n,normal,true);
            Map(mat,"_MaskMap",n,n,mask,true);
            mat.SetFloat("_NormalMapSpace",0);
            mat.SetFloat("_NormalScale",1);
            mat.SetColor("_BaseColor",Color.white);
            if(kind==CotSurface.Film)
            {
                mat.SetFloat("_SurfaceType",1);
                mat.SetFloat("_EnableBlendModePreserveSpecularLighting",0);
                mat.SetColor("_BaseColor",new Color(.38f,.135f,.16f,.29f));
                mat.renderQueue=3000;
            }
        }
        HDMaterial.ValidateMaterial(mat);
    }
}