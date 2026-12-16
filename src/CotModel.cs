using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LethalTrauma;

// Local origin is the centre of the placement box. Build one submesh per finish,
// so the vanilla build tool can use the full silhouette as its ghost.
internal sealed class CotModel
{
    readonly List<Vector3> vertices=new();
    readonly List<Vector2> uv=new();
    readonly List<Material> materials=new();
    readonly List<List<int>> faces=new();
    readonly Dictionary<int,int> finishes=new();
    readonly Shader shader=Shader.Find("HDRP/Lit");
    const int Steel=0x343E49, Chrome=0xB4C0CA, Nylon=0x15191D, Vinyl=0x193E5E,
        Paint=0x9BA2A8, White=0xDCE2E4, Wear=0x596068, Insert=0x1E4D7B, Navy=0x1A2B52,
        Seam=0x629BBA, Amber=0xFFA222, Green=0x39FF97, Cyan=0x22D9FF, Fluid=0x4A0507, Film=0xE2EAEA;

    int Finish(int rgb)
    {
        if(finishes.TryGetValue(rgb,out int index)) return index;
        var mat=new Material(shader){name="LT cot "+rgb.ToString("X6")};
        var finish=rgb switch
        {
            Vinyl=>CotSurface.Vinyl, Steel=>CotSurface.Steel, Chrome=>CotSurface.Chrome,
            Paint=>CotSurface.Enamel, White or Insert or Navy or Wear=>CotSurface.Plastic,
            Film=>CotSurface.Film, _=>CotSurface.Plain
        };
        CotFinish.Apply(mat,rgb,finish,rgb==Green || rgb==Amber || rgb==Cyan,rgb==Nylon);
        index=materials.Count;
        materials.Add(mat); faces.Add(new List<int>()); finishes.Add(rgb,index);
        return index;
    }

    // Rings are clockwise when viewed from above (+X towards +Z).
    void Skin(int first,int sides,int rings,int rgb,Vector3 u,Vector3 v)
    {
        var t=faces[Finish(rgb)];
        void Tri(int a,int b,int c){ t.Add(a); t.Add(b); t.Add(c); }
        // Unwrap along the perimeter. Duplicate the join and the caps so tangents
        // never interpolate through a UV discontinuity or across a hard rim.
        var ring=vertices.GetRange(first,sides*rings);
        vertices.RemoveRange(first,ring.Count);
        var arc=new float[sides+1];
        for(int i=1;i<=sides;i++)
            arc[i]=arc[i-1]+Vector3.Distance(ring[i-1],ring[i%sides]);
        for(int j=0;j<rings;j++)
        for(int i=0;i<=sides;i++)
        {
            vertices.Add(ring[j*sides+i%sides]);
            float height=rings==4?(j==1?.1f:j==2?.9f:j/3f):j/(rings-1f);
            uv.Add(new Vector2(arc[i]/arc[sides],height));
            if(i==sides || j==0) continue;
            int a=first+(j-1)*(sides+1)+i,b=a+sides+1;
            Tri(a,b,a+1); Tri(a+1,b,b+1);
        }
        for(int cap=0;cap<2;cap++)
        {
            int start=vertices.Count;
            var min=Vector2.positiveInfinity;
            var max=Vector2.negativeInfinity;
            for(int i=0;i<sides;i++)
            {
                var point=ring[cap*(rings-1)*sides+i];
                vertices.Add(point);
                var p=new Vector2(Vector3.Dot(point,u),Vector3.Dot(point,v));
                min=Vector2.Min(min,p); max=Vector2.Max(max,p);
                uv.Add(p);
            }
            for(int i=start;i<start+sides;i++)
                uv[i]=new Vector2(Mathf.InverseLerp(min.x,max.x,uv[i].x),Mathf.InverseLerp(min.y,max.y,uv[i].y));
            for(int i=1;i<sides-1;i++)
                if(cap==0) Tri(start,start+i,start+i+1);
                else Tri(start,start+i+1,start+i);
        }
    }

    void Label(Vector3 centre,Vector3 width,Vector3 height,int id)
    {
        int start=vertices.Count;
        vertices.Add(centre-width/2-height/2); uv.Add(Vector2.zero);
        vertices.Add(centre-width/2+height/2); uv.Add(Vector2.up);
        vertices.Add(centre+width/2+height/2); uv.Add(Vector2.one);
        vertices.Add(centre+width/2-height/2); uv.Add(Vector2.right);
        faces[Finish(id)].AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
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
        Skin(start,10,2,rgb,q*Vector3.right,q*Vector3.forward);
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
        Skin(start,8,4,rgb,q*Vector3.right,q*Vector3.forward);
    }

    Mesh Mesh(string name)
    {
        var mesh=new Mesh{name=name};
        mesh.SetVertices(vertices);
        mesh.SetUVs(0,uv);
        mesh.subMeshCount=faces.Count;
        for(int i=0;i<faces.Count;i++) mesh.SetTriangles(faces[i],i);
        mesh.RecalculateNormals();mesh.RecalculateTangents();mesh.RecalculateBounds();
        return mesh;
    }

    // The treads, hinges and raised panels share the same ring builder.
    void Rounded(Vector3 centre,Vector3 size,float radius,int color,Quaternion rotation)
    {
        int start=vertices.Count;
        for(int layer=0;layer<4;layer++)
        {
            float inset=layer==0 || layer==3?Mathf.Min(.009f,size.z*.22f):0;
            float depth=(layer<2?1:-1)*(size.z*.5f-(inset>0?0:Mathf.Min(.009f,size.z*.22f)));
            for(int corner=0;corner<4;corner++)
            for(int i=0;i<5;i++)
            {
                float a=(corner+i*.25f)*Mathf.PI*.5f;
                float x=(corner==0 || corner==3?1:-1)*(size.x*.5f-radius);
                float y=(corner<2?1:-1)*(size.y*.5f-radius);
                vertices.Add(centre+rotation*new Vector3(x+(radius-inset)*Mathf.Cos(a),y+(radius-inset)*Mathf.Sin(a),depth));
            }
        }
        Skin(start,20,4,color,rotation*Vector3.right,rotation*Vector3.up);
    }

    void Cable(Vector3 a,Vector3 b,Vector3 c,Vector3 d,float width,int color)
    {
        Vector3 prev=a;
        for(int i=1;i<=16;i++)
        {
            float t=i/16f,u=1-t;
            var point=u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
            Tube(prev,point,width,color);
            prev=point;
        }
    }

    void Caster(float x,float z,float yaw)
    {
        Vector3 Axis(float u,float y,float w)=>new Vector3(x,y,z)+Quaternion.Euler(0,yaw,0)*new Vector3(u,0,w);
        Box(x,.336f,z,.061f,.238f,.061f,Paint);
        Box(x,.42f,z,.076f,.045f,.076f,Steel);
        Tube(Axis(0,.177f,0),Axis(0,.236f,0),.029f,Chrome);
        Tube(Axis(0,.169f,0),Axis(0,.19f,0),.052f,Steel);
        Tube(Axis(.036f,.081f,-.031f),Axis(.036f,.081f,.031f),.081f,Nylon);
        Tube(Axis(.036f,.081f,-.033f),Axis(.036f,.081f,.033f),.055f,Paint);
        foreach(int sign in new[]{-1,1})
        {
            Tube(Axis(0,.17f,sign*.041f),Axis(.036f,.081f,sign*.041f),.016f,Steel);
            Tube(Axis(.036f,.081f,sign*.035f),Axis(.036f,.081f,sign*.061f),.015f,Chrome);
        }
        Tube(Axis(-.036f,.154f,-.035f),Axis(-.036f,.154f,.035f),.015f,Amber);
    }

    void Chassis()
    {
        foreach(int side in new[]{-1,1})
        {
            float z=.456f*side;
            Box(0,.451f,z,2.543f,.078f,.061f,Paint,.009f);
            Box(0,.515f,z,2.26f,.04f,.052f,Steel);
            Box(0,.242f,side*.354f,1.97f,.039f,.034f,Paint);
            for(int i=0;i<9;i++)
                Box(i*.221f-.887f,.463f,side*.487f,.021f+(i%3)*.008f,.004f,.002f,Wear);
            float x=side*1.024f;
            Box(x,.446f,0,.079f,.08f,.949f,Paint);
            Box(side*.975f,.24f,0,.035f,.04f,.717f,Paint);
            Caster(x,-.453f,side*27);
            Caster(x,.453f,side*67);
            // Drop-down side guard and two latching pivot arms.
            float outer=side*.555f;
            for(int k=0;k<2;k++)
            {
                float h=.69f+k*.172f;
                Tube(new(-.48f,h,outer),new(.795f,h,outer),.017f,Chrome);
                if(k==1) Tube(new(.01f,h,outer),new(.48f,h,outer),.022f,Insert);
            }
            foreach(float pivot in new[]{-.48f,.795f})
            {
                Tube(new(pivot,.69f,outer),new(pivot,.862f,outer),.017f,Chrome);
                Tube(new(pivot+.095f,.46f,outer),new(pivot,.69f,outer),.022f,Paint);
                Tube(new(pivot+.095f,.46f,z),new(pivot+.095f,.46f,side*.585f),.04f,Steel);
                Tube(new(pivot+.095f,.46f,side*.586f),new(pivot+.095f,.46f,side*.592f),.02f,Insert);
            }
            for(int i=0;i<4;i++) Tube(new(-.28f+i*.29f,.69f,outer),new(-.28f+i*.29f,.86f,outer),.012f,Chrome);
            // Hinged crank with a folding rubber grip.
            float crank=side*.231f;
            Tube(new(1.13f,.423f,crank),new(1.345f,.423f,crank),.033f,Chrome);
            Tube(new(1.345f,.423f,crank),new(1.345f,.308f,crank+side*.052f),.014f,Steel);
            Tube(new(1.345f,.308f,crank+side*.052f),new(1.345f,.308f,crank+side*.155f),.019f,Nylon);
        }
        for(int i=-12;i<=12;i++) Tube(new(i*.078f,.259f,-.35f),new(i*.078f,.259f,.35f),.005f,Chrome);
        for(int i=-4;i<=4;i++) Tube(new(-.97f,.25f,i*.079f),new(.97f,.25f,i*.079f),.005f,Steel);
        foreach(int end in new[]{-1,1})
        {
            float x=end*1.262f,top=end<0?1.34f:.913f;
            foreach(int side in new[]{-1,1})
            {
                Box(x,.486f,side*.432f,.072f,.154f,.073f,Steel);
                Tube(new(x,.521f,side*.432f),new(x,top-.128f,side*.432f),.024f,Chrome);
                Tube(new(x,.509f,side*.465f),new(x,.509f,side*.486f),.014f,Amber);
            }
            var facing=Quaternion.Euler(0,90,0);
            float bottom=end<0?.84f:.518f;
            Rounded(new(x,(top+bottom)/2,0),new(1.064f,top-bottom,.066f),.086f,White,facing);
            for(int sign=-1;sign<=1;sign+=2)
            {
                Rounded(new(x+sign*.036f,(top+bottom)*.5f,0),new(.787f,.202f,.015f),.052f,Insert,facing);
                if(end==1 && sign==1)
                    Label(new(x+.045f,(top+bottom)*.5f,0),Vector3.forward*.688f,Vector3.up*.172f,CotPrint.Bay);
                else
                {
                    Box(x+sign*.045f,(top+bottom)*.5f,0,.005f,.124f,.032f,White);
                    Box(x+sign*.045f,(top+bottom)*.5f,0,.005f,.032f,.124f,White);
                }
                foreach(int pin in new[]{-1,1})
                    Tube(new(x,(top+bottom)*.5f,pin*.465f),new(x+sign*.036f,(top+bottom)*.5f,pin*.465f),.012f,Steel);
            }
        }
    }

    void Mattress(float left,float right)
    {
        // Vertical end faces stay apart even on the inside of a bend.
        float lo=left+.006f,hi=right-.006f;
        int first=vertices.Count;
        for(int j=0;j<4;j++)
        {
            float inset=j==0 || j==3?.017f:0;
            float y=j==0?-.148f:j==1?-.126f:j==2?-.023f:0;
            float a=lo+inset,b=hi-inset,c=.497f-inset;
            void Point(float x,float z)=>vertices.Add(new Vector3(x,BedProfile.Height(x)+y,z));
            Point(b,-c+.036f);Point(b,c-.036f);Point(b-.036f,c);Point(a+.036f,c);
            Point(a,c-.036f);Point(a,-c+.036f);Point(a+.036f,-c);Point(b-.036f,-c);
        }
        Skin(first,8,4,Vinyl,Vector3.right,Vector3.forward);
        float angle=Mathf.Atan2(BedProfile.Height(hi)-BedProfile.Height(lo),hi-lo);
        float mid=(lo+hi)*.5f;
        Box(mid,BedProfile.Height(mid)-.167f,0,(hi-lo-.024f)/Mathf.Cos(angle),.031f,.942f,Paint,.006f,angle*Mathf.Rad2Deg);
        foreach(int s in new[]{-1,1})
        {
            float z=s*.498f;
            Tube(new(lo+.037f,BedProfile.Height(lo+.037f)-.051f,z),new(hi-.037f,BedProfile.Height(hi-.037f)-.051f,z),.004f,Seam);
        }
    }

    void Pouch(int material,float bottom,float top,float width,float depth)
    {
        // Pinched welded ends, filled belly and a flat liquid level.
        int start=vertices.Count;
        const int sides=24;
        var levels=new[]{0f,.07f,.18f,.5f,.8f,.93f,1f};
        foreach(float t in levels)
        {
            float fullness=Mathf.Min(1,Mathf.Min(t,material==Film?1-t:1)*5.5f);
            for(int i=0;i<sides;i++)
            {
                float a=i*2*Mathf.PI/sides;
                float x=Mathf.Cos(a),z=Mathf.Sin(a);
                float y=bottom+(top-bottom)*t;
                // Both layers taper toward the same lower seal.
                float taper=Mathf.Clamp01(Mathf.Min(y-1.661f,1.948f-y)*18);
                vertices.Add(new Vector3(-1.03f+width*x*(.76f+.24f*taper),
                    y,-.417f+depth*z*(1+.44f*x*x)*(.12f+.88f*fullness)));
            }
        }
        Skin(start,sides,levels.Length,material,Vector3.right,Vector3.forward);
    }

    void HeadUnit()
    {
        // Curved Balkan frame and nylon suspension.
        Tube(new(-1.257f,.496f,.475f),new(-1.207f,1.928f,.475f),.024f,Paint);
        Tube(new(-1.207f,1.33f,.475f),new(-1.207f,1.429f,.475f),.032f,Steel);
        Cable(new(-1.207f,1.928f,.475f),new(-1.207f,2.18f,.475f),new(-1.047f,2.161f,.372f),new(-.947f,2.161f,.304f),.023f,Paint);
        Tube(new(-.947f,2.161f,.304f),new(-.294f,2.161f,-.056f),.023f,Paint);
        Tube(new(-.454f,2.161f,.032f),new(-.342f,2.161f,-.03f),.032f,Steel);
        Box(-.398f,1.982f,0,.019f,.355f,.052f,Nylon);
        Box(-.398f,1.928f,0,.026f,.036f,.062f,Chrome);
        foreach(int s in new[]{-1,1})
            Tube(new(-.398f,1.823f,0),new(-.398f,1.643f,s*.141f),.012f,Steel);
        Tube(new(-.398f,1.643f,-.148f),new(-.398f,1.643f,.148f),.019f,Nylon);

        // Infusion line terminates at the top socket on the monitor.
        Tube(new(-1.252f,.445f,-.417f),new(-1.252f,2.05f,-.417f),.014f,Chrome);
        Tube(new(-1.252f,.456f,-.417f),new(-1.252f,1.378f,-.417f),.024f,Steel);
        Tube(new(-1.252f,2.04f,-.417f),new(-.914f,2.04f,-.417f),.012f,Chrome);
        Tube(new(-1.03f,2.04f,-.417f),new(-1.03f,1.955f,-.417f),.008f,Steel);
        Pouch(Film,1.661f,1.948f,.089f,.032f);
        Pouch(Fluid,1.674f,1.906f,.083f,.028f);
        Box(-1.03f,1.951f,-.417f,.15f,.015f,.012f,White);
        Box(-1.03f,1.665f,-.417f,.131f,.011f,.013f,White);
        Label(new(-1.03f,1.81f,-.450f),Vector3.right*.119f,Vector3.up*.119f,CotPrint.Blood);
        Tube(new(-1.03f,1.67f,-.417f),new(-1.03f,1.589f,-.417f),.014f,Seam);
        Cable(new(-1.03f,1.589f,-.417f),new(-1.03f,1.51f,-.417f),new(-.905f,1.58f,-.56f),new(-.905f,1.463f,-.56f),.006f,Seam);
        Tube(new(-.905f,1.418f,-.56f),new(-.905f,1.47f,-.56f),.016f,Chrome);
    }

    void Monitor()
    {
        Label(new(-.5615f,1.242f,-.552f),Vector3.up*.18f,Vector3.back*.09f,CotPrint.Pump);
        Box(-1.065f,.782f,-.534f,.044f,.672f,.044f,Steel);
        Box(-.918f,1.166f,-.534f,.35f,.036f,.058f,Chrome);
        Rounded(new(-.844f,1.242f,-.552f),new(.562f,.393f,.146f),.044f,White,Quaternion.identity);
        Rounded(new(-.844f,1.242f,-.627f),new(.535f,.36f,.019f),.028f,Navy,Quaternion.identity);
        Rounded(new(-.893f,1.244f,-.639f),new(.412f,.271f,.012f),.017f,Nylon,Quaternion.identity);
        foreach(int s in new[]{-1,1})
            Tube(new(-.578f,1.242f+s*.114f,-.54f),new(-.49f,1.242f+s*.114f,-.54f),.015f,White);
        Tube(new(-.49f,1.128f,-.54f),new(-.49f,1.356f,-.54f),.018f,White);
        Tube(new(-.637f,1.161f,-.636f),new(-.637f,1.161f,-.678f),.034f,White);
        Box(-.637f,1.176f,-.679f,.005f,.022f,.003f,Navy);
        for(int i=0;i<3;i++)
        {
            float y=1.36f-i*.053f;
            Tube(new(-.637f,y,-.634f),new(-.637f,y,-.652f),.017f,i==0?Amber:i==1?Green:Cyan);
        }
        for(int i=0;i<6;i++) Box(-.838f+i*.023f,1.435f,-.55f,.009f,.009f,.062f,Navy);
        Tube(new(-1.111f,1.178f,-.55f),new(-1.156f,1.178f,-.55f),.015f,Cyan);
        Cable(new(-1.156f,1.178f,-.55f),new(-1.321f,1.16f,-.608f),new(-1.204f,.457f,-.619f),new(-.894f,.452f,-.614f),.008f,Navy);
        Cable(new(-.894f,.452f,-.614f),new(-.29f,.452f,-.621f),new(-.28f,.876f,-.502f),new(-.166f,.806f,-.384f),.008f,Navy);
        Box(-.166f,.806f,-.384f,.052f,.025f,.032f,Seam);
    }

    internal static void Build(MedicalCot cot)
    {
        GameObject Child(string name)
        {
            var obj=new GameObject(name);
            obj.transform.SetParent(cot.transform,false);
            return obj;
        }
        var m=new CotModel();
        m.Chassis();
        m.Mattress(-1.207f,BedProfile.Hip);
        m.Mattress(BedProfile.Hip,BedProfile.Seat);
        m.Mattress(BedProfile.Seat,BedProfile.Knee);
        m.Mattress(BedProfile.Knee,1.204f);
        m.HeadUnit();
        m.Monitor();
        for(int i=0;i<m.vertices.Count;i++) m.vertices[i]-=Vector3.up*BedProfile.Pivot;
        var model=Child("Hospital bed");
        var filter=model.AddComponent<MeshFilter>();
        filter.sharedMesh=m.Mesh("Articulated bed, trapeze and infusion pump");
        model.AddComponent<MeshRenderer>().sharedMaterials=m.materials.ToArray();
        cot.place.mainMesh=filter;

        void Hull(string name,Vector3 centre,Vector3 size,float tilt=0)
        {
            var obj=Child(name);
            obj.transform.localPosition=centre-Vector3.up*BedProfile.Pivot;
            obj.transform.localRotation=Quaternion.Euler(0,0,tilt);
            obj.AddComponent<BoxCollider>().size=size;
        }
        Hull("Base",new(0,.345f,0),new(2.52f,.68f,1.055f));
        Hull("Backrest",new(-.666f,.913f,0),new(1.18f,.14f,1),-BedProfile.BackAngle);
        Hull("Headboard",new(-1.262f,1.09f,0),new(.066f,.5f,1.064f));
        Hull("Monitor",new(-.845f,1.24f,-.557f),new(.563f,.39f,.17f));
        Hull("IV post",new(-1.25f,1.25f,-.416f),new(.052f,1.61f,.052f));
        Hull("Trapeze post",new(-1.207f,1.22f,.475f),new(.052f,1.53f,.052f));
        Hull("Footboard",new(1.262f,.715f,0),new(.066f,.39f,1.064f));

        var display=Child("SpO2 - BPM");
        display.transform.localPosition=new Vector3(-.893f,1.244f-BedProfile.Pivot,-.646f);
        var screen=new Mesh{name="Bedside monitor glass",
            vertices=new[]{new Vector3(-.194f,-.116f,0),new Vector3(-.194f,.116f,0),
                new Vector3(.194f,.116f,0),new Vector3(.194f,-.116f,0)},
            uv=new[]{Vector2.zero,Vector2.up,Vector2.one,Vector2.right},
            triangles=new[]{0,1,2,0,2,3}};
        screen.RecalculateNormals();
        display.AddComponent<MeshFilter>().sharedMesh=screen;
        cot.glass=display.AddComponent<MeshRenderer>();
        cot.glass.shadowCastingMode=ShadowCastingMode.Off;
    }
}
