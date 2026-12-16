using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LethalTrauma;

// Local origin is the centre of the placement box. Build one submesh per finish,
// so the vanilla build tool can use the full silhouette as its ghost.
internal sealed class CotModel
{
    readonly List<Vector3> vertices=new();
    readonly List<Material> materials=new();
    readonly List<List<int>> faces=new();
    readonly Dictionary<int,int> finishes=new();
    readonly Shader shader=Shader.Find("HDRP/Lit");
    const int Steel=0x2B3137, Chrome=0xA6B4B8, Nylon=0x1E2226, Vinyl=0x2A6F7B,
        Pad=0x357E8B, Trim=0x72A6A7, Orange=0xEE823F, Green=0x39FF97, Red=0xFF3722, Fluid=0xB12735;

    int Finish(int rgb)
    {
        if(finishes.TryGetValue(rgb,out int index)) return index;
        Color color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
        var mat=new Material(shader){name="LT cot "+rgb.ToString("X6")};
        mat.SetColor("_BaseColor",color);
        mat.SetFloat("_Metallic",rgb==Chrome?.87f:rgb==Steel?.62f:.04f);
        mat.SetFloat("_Smoothness",rgb==Chrome?.67f:rgb==Nylon?.14f:.36f);
        if(rgb==Green || rgb==Red)
        {
            mat.SetColor("_EmissiveColor",color.linear*6);
            mat.SetColor("_EmissiveColorLDR",color);
        }
        if(rgb==Fluid)
        {
            color.a=.72f;
            mat.SetColor("_BaseColor",color);
            mat.SetFloat("_SurfaceType",1);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetFloat("_SrcBlend",(float)BlendMode.One);
            mat.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite",0);
            mat.renderQueue=(int)RenderQueue.Transparent;
        }
        index=materials.Count;
        materials.Add(mat); faces.Add(new List<int>()); finishes.Add(rgb,index);
        return index;
    }

    // Rings are clockwise when viewed from above (+X towards +Z).
    void Skin(int first,int sides,int rings,int rgb)
    {
        var t=faces[Finish(rgb)];
        void Tri(int a,int b,int c){ t.Add(a); t.Add(b); t.Add(c); }
        int last=first+sides*(rings-1);
        for(int i=1;i<sides-1;i++)
        {
            Tri(first,first+i,first+i+1);
            Tri(last,last+i+1,last+i);
        }
        for(int j=0;j<rings-1;j++)
        for(int i=0;i<sides;i++)
        {
            int a=first+j*sides+i,b=first+j*sides+(i+1)%sides;
            Tri(a,a+sides,b); Tri(b,a+sides,b+sides);
        }
    }

    void Tube(Vector3 a,Vector3 b,float radius,int rgb)
    {
        int start=vertices.Count;
        var q=Quaternion.FromToRotation(Vector3.up,b-a);
        foreach(var end in new[]{a,b})
        for(int i=0;i<10;i++)
        {
            float angle=i*Mathf.PI/5;
            vertices.Add(end+q*new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius);
        }
        Skin(start,10,2,rgb);
    }

    void Box(float x,float y,float z,float w,float h,float d,int rgb,float bevel=.003f,float tilt=0)
    {
        int start=vertices.Count;
        var q=Quaternion.Euler(0,0,tilt);
        float b=Mathf.Min(bevel,Mathf.Min(w,Mathf.Min(h,d))*.36f);
        for(int j=0;j<4;j++)
        {
            float inset=j==0 || j==3?b*.76f:0;
            float v=j==0?-h/2:j==1?-h/2+b:j==2?h/2-b:h/2;
            float a=w/2-inset,c=d/2-inset,r=b-inset;
            void Point(float u,float l)=>vertices.Add(new Vector3(x,y,z)+q*new Vector3(u,v,l));
            Point(a,-c+r);Point(a,c-r);Point(a-r,c);Point(-a+r,c);
            Point(-a,c-r);Point(-a,-c+r);Point(-a+r,-c);Point(a-r,-c);
        }
        Skin(start,8,4,rgb);
    }

    Mesh Mesh(string name)
    {
        var mesh=new Mesh{name=name};
        mesh.SetVertices(vertices);
        mesh.subMeshCount=faces.Count;
        for(int i=0;i<faces.Count;i++) mesh.SetTriangles(faces[i],i);
        mesh.RecalculateNormals();mesh.RecalculateBounds();
        return mesh;
    }

    void Assemble()
    {
        // Floor-relative measurements. Translate once for the build-mode pivot.
        Box(0,.465f,0,2.04f,.075f,.81f,Steel,.026f);
        foreach(int s in new[]{-1,1})
        {
            float z=s*.414f;
            Tube(new(-1,.47f,z),new(1,.47f,z),.029f,Chrome);
            Tube(new(-.86f,.165f,s*.34f),new(.86f,.165f,s*.34f),.021f,Steel);
            Tube(new(s*.856f,.16f,-.35f),new(s*.856f,.16f,.35f),.021f,Steel);
            for(int i=-1;i<=1;i+=2)
            {
                float x=.88f*i;
                Tube(new(x,.04f,s*.355f),new(i*.75f,.47f,s*.31f),.036f,Steel);
                Tube(new(x,0,s*.355f),new(x,.055f,s*.355f),.058f,Nylon);
                Tube(new(x,.055f,s*.355f),new(x-.016f*i,.11f,s*.349f),.039f,Chrome);
                Tube(new(i*.73f,.47f,z),new(i*.63f,.28f,z),.018f,Chrome);
                Tube(new(i*.73f,.47f,z-.03f*s),new(i*.73f,.47f,z+.03f*s),.041f,Steel);
                Box(i*.73f,.47f,z+.035f*s,.044f,.017f,.008f,Orange);
            }
            Tube(new(-.63f,.28f,z),new(.63f,.28f,z),.022f,Chrome);
            Tube(new(-.3f,.28f,z),new(.3f,.28f,z),.027f,Nylon);
            for(int i=0;i<3;i++)
            {
                float x=(i-1)*.67f;
                if(s==1) Box(x,.57f,0,.657f,.14f,.78f,i==1?Pad:Vinyl,.048f);
                Tube(new(x-.29f,.59f,s*.391f),new(x+.29f,.59f,s*.391f),.004f,Trim);
                for(int n=0;n<13;n++)
                    Box(x-.27f+n*.045f,.566f,s*.391f,.021f,.003f,.002f,Trim);
            }
            float belt=s*.47f;
            Box(belt,.646f,0,.092f,.014f,.79f,Nylon);
            Box(belt,.657f,-.16f,.121f,.022f,.088f,Chrome);
            Box(belt,.67f,-.16f,.08f,.009f,.056f,Steel);
            Box(belt,.676f,-.16f,.028f,.005f,.048f,Orange);
            foreach(int side in new[]{-1,1})
                Box(belt,.57f,side*.397f,.093f,.158f,.012f,Nylon);
        }
        Box(-.805f,.705f,0,.36f,.134f,.61f,Pad,.052f,-11);
        Box(-.805f,.744f,0,.337f,.072f,.56f,Trim,.026f,-11);
        // IV hanger, fluid pouch and return line.
        Tube(new(-.969f,.42f,.39f),new(-.969f,1.79f,.39f),.017f,Chrome);
        Tube(new(-.969f,.46f,.39f),new(-.969f,1.13f,.39f),.027f,Steel);
        Tube(new(-.969f,1.78f,.39f),new(-.69f,1.78f,.39f),.014f,Chrome);
        Tube(new(-.74f,1.78f,.39f),new(-.74f,1.69f,.39f),.008f,Chrome);
        Box(-.74f,1.555f,.39f,.17f,.285f,.057f,Fluid,.027f);
        Box(-.74f,1.69f,.39f,.155f,.03f,.06f,Trim);
        Box(-.74f,1.57f,.357f,.113f,.076f,.005f,0xC2CECD);
        Box(-.74f,1.57f,.352f,.068f,.012f,.004f,Fluid);
        Tube(new(-.74f,1.43f,.39f),new(-.74f,1.34f,.39f),.015f,Trim);
        Vector3 last=new(-.74f,1.34f,.39f);
        for(int i=1;i<=16;i++)
        {
            float t=i/16f;
            Vector3 next=new(-.74f+.43f*t*t,1.34f-.83f*t-.17f*Mathf.Sin(t*Mathf.PI),.39f+.045f*t);
            Tube(last,next,.005f,Trim);last=next;
        }
        Tube(new(-.982f,.45f,-.385f),new(-.982f,1.27f,-.385f),.026f,Steel);
        Box(-.83f,1.21f,-.38f,.4f,.31f,.14f,Steel,.029f);
        Box(-.83f,1.225f,-.454f,.355f,.218f,.014f,0x081717);
        for(int i=0;i<6;i++) Box(-.963f+i*.052f,1.161f,-.464f,.04f,.035f,.008f,0x244137);
        for(int i=0;i<3;i++) Box(-.955f+i*.042f,1.085f,-.451f,.024f,.014f,.012f,i==0?Orange:Chrome);
        Box(-.977f,.33f,0,.17f,.24f,.52f,Steel,.018f);
        Box(-1.066f,.33f,0,.009f,.14f,.04f,Orange);
        Box(-1.066f,.33f,0,.009f,.04f,.14f,Orange);
        for(int i=0;i<vertices.Count;i++) vertices[i]-=Vector3.up*.91f;
    }

    internal static void Build(MedicalCot cot)
    {
        var m=new CotModel();
        m.Assemble();
        // Layer 26 is raycast-only and excluded from gameplayCamera.
        var model=Child("Frame, mattress and monitor");
        var filter=model.AddComponent<MeshFilter>();
        filter.sharedMesh=m.Mesh("Cot frame and upholstery");
        model.AddComponent<MeshRenderer>().sharedMaterials=m.materials.ToArray();
        cot.place.mainMesh=filter;
        GameObject Child(string name)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(cot.transform,false);
            return obj;
        }
        var hull=Child("Mattress and base").AddComponent<BoxCollider>();
        hull.center=new Vector3(0,-.59f,0);
        hull.size=new Vector3(2.07f,.63f,.87f);
        var stand=Child("IV stand").AddComponent<BoxCollider>();
        stand.center=new Vector3(-.968f,.29f,.39f);
        stand.size=new Vector3(.064f,1.17f,.064f);
        GameObject Light(string name,CotModel shape,int rgb)
        {
            var obj=Child(name);
            obj.AddComponent<MeshFilter>().sharedMesh=shape.Mesh(name);
            obj.AddComponent<MeshRenderer>().sharedMaterial=m.materials[m.Finish(rgb)];
            foreach(var mat in shape.materials) Object.Destroy(mat);
            return obj;
        }
        cot.bars=new GameObject[6];
        for(int i=0;i<6;i++)
        {
            var bar=new CotModel();
            bar.Box(-.963f+i*.052f,.251f,-.471f,.04f,.035f,.006f,Green);
            cot.bars[i]=Light("Charge "+(i+1),bar,Green);
        }
        var trace=new CotModel();
        float[] wave={0,0,.012f,0,-.016f,.062f,-.026f,0,0,.019f,0,0};
        for(int i=1;i<wave.Length;i++)
            trace.Tube(new(-.98f+(i-1)*.027f,.35f+wave[i-1],-.469f),new(-.98f+i*.027f,.35f+wave[i],-.469f),.004f,Green);
        cot.ready=Light("Online",trace,Green);
        var red=new CotModel();
        red.Box(-.83f,.35f,-.469f,.29f,.008f,.005f,Red);
        cot.empty=Light("Empty",red,Red);
        cot.empty.SetActive(false);
    }
}