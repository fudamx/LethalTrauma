using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;
using Object=UnityEngine.Object;

namespace LethalTrauma;
internal sealed class Atmosphere
{
    readonly EyeAdaptation eyes=new();
    Volume? volume;
    VolumeProfile? profile;
    ColorAdjustments? color;
    Vignette? tunnel;
    Bloom? bloom;
    MotionBlur? blur;
    float beat;
    RenderTexture? probe;
    readonly float[] samples=new float[48];
    bool pending;
    int generation;
    float luminance=.35f,next,adapt;
    readonly Dictionary<PlayerControllerB,(Vector3 position,float distance)> tracks=new();
    ChromaticAberration? aberration;
    readonly List<Material> materials=new();
    int triangles;
    readonly FrameWindow frames=new();
    float nextDiagnostic;
    internal string Performance=>frames.Summary;
    internal bool Diagnostic;
    internal string Status="LT 0.28.3 | Waiting for player";
    Mesh? lower;
    SuitEdges? seams;
    readonly ThighCaps thighs=new();
    SkinnedMeshRenderer? boundSkin;
    readonly List<int> waistEdges=new();
    readonly List<Vector3> liningPoints=new();
    readonly List<int> liningTriangles=new();
    Mesh? lining;
    Material? liningMaterial;

    void DrawLining(Matrix4x4 matrix,int layer,Camera camera)
    {
        if(waistEdges.Count==0) return;
        if(liningMaterial==null)
        {
            var shader=Shader.Find("HDRP/Lit");
            if(shader==null) return;
            liningMaterial=new Material(shader);
            liningMaterial.SetColor("_BaseColor",new Color32(38,28,21,255));
            liningMaterial.SetFloat("_Smoothness",.08f);
            liningMaterial.SetFloat("_DoubleSidedEnable",1);
            HDMaterial.ValidateMaterial(liningMaterial);
        }
        if(lining==null){lining=new Mesh();lining.MarkDynamic();}
        liningPoints.Clear();liningTriangles.Clear();
        var centre=Vector3.zero;
        foreach(int i in waistEdges) centre+=pose[i];
        liningPoints.Add(centre/waistEdges.Count+matrix.inverse.MultiplyVector(Vector3.down*.035f));
        for(int i=0;i<waistEdges.Count;i+=2)
        {
            liningPoints.Add(pose[waistEdges[i]]);
            liningPoints.Add(pose[waistEdges[i+1]]);
            liningTriangles.Add(0);liningTriangles.Add(i+1);liningTriangles.Add(i+2);
        }
        lining.Clear();
        lining.SetVertices(liningPoints);
        lining.SetTriangles(liningTriangles,0);
        lining.RecalculateNormals();
        Graphics.DrawMesh(lining,matrix,liningMaterial,layer,camera,0,null,ShadowCastingMode.Off,false);
    }
    readonly List<Vector3> pose=new();
    bool cachedCrawl;
    Report cachedLoss;
    Mesh? source;
    int[][]? indices;
    readonly List<int> used=new();

    readonly Dictionary<int,AudioClip> sounds=new();
    AudioSource? heartbeat;
    float nextBeat,scan,threat;
    bool alone;
    AudioClip Sound(int id)
    {
        if(sounds.TryGetValue(id,out var clip)) return clip;
        var samples=id==4?BreathSound.Make(0):BreathSound.Foley(id);
        clip=AudioClip.Create("LT foley "+id,samples.Length,1,BreathSound.Rate,false);
        clip.SetData(samples,0);
        return sounds[id]=clip;
    }
    internal void NearbyBreath(PlayerControllerB p)
    {
        var go=new GameObject("LT nearby breath");
        go.transform.SetParent(p.transform,false);
        go.transform.localPosition=Vector3.up*1.45f;
        var source=go.AddComponent<AudioSource>();
        source.clip=Sound(4); source.volume=.055f; source.dopplerLevel=0; source.spatialBlend=1; source.maxDistance=4;
        source.rolloffMode=AudioRolloffMode.Linear;
        source.Play();Object.Destroy(go,1.3f);
    }
    void Sample(Camera cam)
    {
        if(pending || Time.unscaledTime<next) return;
        next=Time.unscaledTime+.18f;
        if(cam.targetTexture==null || !SystemInfo.supportsAsyncGPUReadback)
        {
            LightProbes.GetInterpolatedProbe(cam.transform.position,null,out var sh);
            luminance=eyes.Sample(Mathf.Clamp01((sh[0,0]+sh[1,0]+sh[2,0])*.25f));
            return;
        }
        if(probe==null) probe=new RenderTexture(12,8,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear);
        var previous=RenderTexture.active;
        try {Graphics.Blit(cam.targetTexture,probe);}
        finally {RenderTexture.active=previous;}
        int token=generation;

        pending=true;
        AsyncGPUReadback.Request(probe,0,TextureFormat.RGBA32,request=>
        {
            if(token!=generation) return;
            pending=false;
            if(request.hasError) return;
            var pixels=request.GetData<Color32>();
            if(pixels.Length!=96) return;
            int index=0;
            for(int y=1;y<7;y++) for(int x=2;x<10;x++)
            {
                var c=pixels[y*12+x];
                float l=(.2126f*c.r+.7152f*c.g+.0722f*c.b)/255f;
                samples[index++]=l;
            }
            luminance=eyes.Sample(EyeAdaptation.Meter(samples));
        });
    }

    internal void Update(PlayerControllerB player,TraumaState body)
    {
        var life=body.Life;
        var cam=player.gameplayCamera;
        if(cam==null) return;
        if(!life.Down && !life.EyesClosed) Sample(cam);
        float bright=Mathf.InverseLerp(.48f,.9f,luminance);
        bool moving=player.moveInputVector.sqrMagnitude>.01f && !life.Down;
        bool sprint=player.isSprinting && body.CanRun && moving;
        float effort=moving?((sprint?0:body.Crawling?24:11)+Mathf.Clamp((player.carryWeight-1)*21,0,24)):0;
        float injury=((body.Regional&Report.Concussion)!=0?14f:0)+body.FeltPain*15+body.Shock*32+body.Bleeding*6+life.Missing*4+Mathf.Clamp((60-player.health)*.25f,0,15);
        if(Time.time>=scan)
        {
            scan=Time.time+.35f; alone=true; threat=0;
            foreach(var mate in StartOfRound.Instance.allPlayerScripts)
                if(mate!=null && mate!=player && mate.isPlayerControlled && !mate.isPlayerDead &&
                    (mate.transform.position-player.transform.position).sqrMagnitude<100) {alone=false;break;}
            var enemies=RoundManager.Instance?.SpawnedEnemies;
            if(enemies!=null) foreach(var enemy in enemies)
                if(enemy!=null && !enemy.isEnemyDead && enemy.isOutside!=player.isInsideFactory)
                    threat=Mathf.Max(threat,Mathf.InverseLerp(13,2,Vector3.Distance(player.transform.position,enemy.transform.position)));
        }
        bool safe=player.isInHangarShipRoom || StartOfRound.Instance.inShipPhase;
        float pressure=life.Surroundings(Time.deltaTime,safe?0:Mathf.InverseLerp(.25f,.025f,luminance),
            safe?0:threat,!safe && alone,body.FeltPain);
        life.Stress(Time.deltaTime,Mathf.Max(StartOfRound.Instance.fearLevel,pressure),bright,sprint,effort,injury);
        float gain=Mathf.Max(BreathSound.BeatVolume(life.Pulse,Plugin.BeatGain),
            (.26f*life.ShockFade+.44f*life.Panic)*Plugin.BeatGain);
        beat=Mathf.Max(0,beat-Time.deltaTime*life.Pulse/16);
        if(heartbeat!=null && heartbeat.gameObject!=cam.gameObject)
        {
            heartbeat.Stop();
            Object.Destroy(heartbeat);
            heartbeat=null;
        }
        if(life.Down || (gain<=0 && life.Distress<=0))
        {
            if(heartbeat!=null && heartbeat.isPlaying) heartbeat.Stop();
        }
        else if(Time.time>=nextBeat)
        {
            beat=1;
            nextBeat=Time.time+60/life.Pulse;
            if(heartbeat==null)
            {
                heartbeat=cam.gameObject.AddComponent<AudioSource>();
                heartbeat.playOnAwake=false;
                heartbeat.spatialBlend=0;
                heartbeat.dopplerLevel=0;
                heartbeat.reverbZoneMix=0;
            }
            if(gain>0) heartbeat.PlayOneShot(Sound(-1),gain);
        }
        eyes.Update(life.EyesClosed && !life.Down?0:Time.deltaTime,luminance,!player.isUnderwater && !life.Down && !body.Terminal,Plugin.GlareScale);
        adapt=eyes.EV;
        float fade=life.Down?0:life.Distress;
        float narrow=life.Down?0:life.Tunnel(beat);
        if(volume==null && (Mathf.Abs(adapt)>.001f || body.Sight>0 || narrow>0 || fade>0))
        {
            var obj=new GameObject("LT outdoor adaptation");
            var hd=cam.GetComponent<HDAdditionalCameraData>();
            if(hd!=null)
            {
                int mask=hd.volumeLayerMask.value;
                for(int i=0;i<32;i++) if((mask&(1<<i))!=0){obj.layer=i;break;}
            }
            volume=obj.AddComponent<Volume>();
            volume.isGlobal=true;volume.priority=1000;
            profile=ScriptableObject.CreateInstance<VolumeProfile>();
            color=profile.Add<ColorAdjustments>(false);
            aberration=profile.Add<ChromaticAberration>(false);
            tunnel=profile.Add<Vignette>(false);
            bloom=profile.Add<Bloom>(false);
            blur=profile.Add<MotionBlur>(false);
            volume.sharedProfile=profile;
        }
        if(volume!=null && color!=null)
        {
            // Fade the override itself, including when returning to the game's grade.
            color.postExposure.Override(adapt<0?-.42f:1.48f);
            float normal=Mathf.Clamp01(adapt/(adapt<0?-.42f:1.48f));
            float visual=life.Down?0:body.Sight;
            volume.weight=Mathf.Max(Mathf.Max(normal,visual),Mathf.Max(fade,narrow));
            float weight=Mathf.Max(.001f,volume.weight);
            float strength=fade/weight;
            color.saturation.Override(-90*strength);
            color.contrast.Override(-32*strength);
            color.colorFilter.Override(Color.Lerp(Color.white,new Color(.68f,.83f,1),life.ShockFade/weight));
            color.saturation.overrideState=color.contrast.overrideState=color.colorFilter.overrideState=fade>0;
            if(tunnel!=null)
            {
                tunnel.active=narrow>0;
                tunnel.intensity.Override(.94f*narrow/weight);
                tunnel.smoothness.Override(.83f);
            }
            if(bloom!=null && blur!=null)
            {
                bloom.active=blur.active=fade>0 && Plugin.GlareScale>0;
                bloom.intensity.Override(.42f*strength*Plugin.GlareScale);
                blur.intensity.Override(.35f*strength*Plugin.GlareScale);
            }
            if(aberration!=null)
            {
                aberration.active=visual>0;
                if(visual>0) aberration.intensity.Override(.52f*visual/volume.weight);
            }
            if(volume.weight>normal) color.postExposure.Override(adapt/weight);
        }
    }

    void Crawl(PlayerControllerB p)
    {
        var pos=p.transform.localPosition;
        if(!tracks.TryGetValue(p,out var state)) state=(pos,0);
        float step=Vector3.ProjectOnPlane(pos-state.position,Vector3.up).magnitude;
        float d=step>.85f?0:state.distance+step;
        tracks[p]=(pos,d>=.43f?0:d);
        if(d<.43f) return;
        var round=StartOfRound.Instance;
        var surfaces=round.footstepSurfaces;
        if(surfaces==null || surfaces.Length==0) return;
        int idx=Mathf.Clamp(p.currentFootstepSurfaceIndex,0,surfaces.Length-1);
        if(Physics.Raycast(p.transform.position+Vector3.up*.38f,Vector3.down,out var hit,1.35f,
            round.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore))
            for(int i=0;i<surfaces.Length;i++)
                if(surfaces[i]!=null && surfaces[i].surfaceTag==hit.collider.tag){idx=i;break;}
        string tag=surfaces[idx]?.surfaceTag?.ToLowerInvariant()??"";
        int type=tag.Contains("metal")?2:tag.Contains("grass") || tag.Contains("snow")?0:
            tag.Contains("gravel") || tag.Contains("rock")?3:1;
        var clip=Sound(type);
        var go=new GameObject("LT fabric drag");
        go.transform.position=p.transform.position+Vector3.up*.18f;
        var audio=go.AddComponent<AudioSource>();
        audio.spatialBlend=1;audio.minDistance=1.2f;audio.maxDistance=8;
        audio.pitch=Random.Range(.91f,1.08f);audio.volume=.28f;
        go.AddComponent<AudioLowPassFilter>().cutoffFrequency=2450;
        audio.clip=clip; audio.Play();
        Object.Destroy(go,clip.length/audio.pitch+.1f);
    }

    readonly CapSurface capSurface=new();
    readonly int[] suitPoints=new int[(int)Site.None];
    readonly float[] quality=new float[(int)Site.None];
    void SelectPoints(Report[] mask,Vector3[] vertices,Transform skin,Transform basis)
    {
        ArrayFill();
        var local=basis.worldToLocalMatrix*skin.localToWorldMatrix;
        foreach(int j in used)
        {
            var v=local.MultiplyPoint3x4(vertices[j]);
            bool leg=(mask[j]&Report.LostLegs)!=0;
            Site site=leg?Anatomy.Part(mask[j]==Report.LostLeftLeg?Limb.LeftLeg:Limb.RightLeg,
                v.y<.18f?2:v.y<.52f?1:0):v.y<.95f?Site.Pelvis:v.y<1.17f?Site.Abdomen:Site.Chest;
            float y=leg?((int)site%3==0?.7f:(int)site%3==1?.34f:.12f):site==Site.Pelvis?.87f:site==Site.Abdomen?1.06f:1.24f;
            float score=v.z-Mathf.Abs(v.y-y)-.5f*Mathf.Abs(Mathf.Abs(v.x)-(leg?.13f:.06f));
            if(score>quality[(int)site]) {quality[(int)site]=score;suitPoints[(int)site]=j;}
        }
        void ArrayFill()
        {
            for(int i=0;i<suitPoints.Length;i++){suitPoints[i]=-1;quality[i]=float.NegativeInfinity;}
        }
    }

    // Build the first-person exclusion mask only when the suit or limb set changes.
    // Use bind space for readable suits so arm strokes never change visibility.
    static void ExcludeGear(SkinnedMeshRenderer skin,Transform player,Transform[] bones,
        Vector3[] baked,Report[] mask,bool[] visible,bool crawling)
    {
        int hip=System.Array.IndexOf(bones,skin.rootBone),neck=-1,chest=-1,left=-1,right=-1;
        for(int i=0;i<bones.Length;i++)
        {
            if(bones[i]==null) continue;
            string name=bones[i].name.ToLowerInvariant();
            if(name is "hips" or "pelvis" or "mixamorig:hips") hip=i;
            if(name is "spine.003" or "chest" or "upperchest" or "mixamorig:spine2") chest=i;
            if(name is "neck" or "mixamorig:neck" or "spine.004") neck=i;
            else if(neck<0 && BoneNames.Match(name,Limb.Head)) neck=i;
            if(BoneNames.Match(name,Limb.LeftLeg)) left=i;
            if(BoneNames.Match(name,Limb.RightLeg)) right=i;
        }
        var mesh=skin.sharedMesh;
        var bind=mesh.isReadable?mesh.bindposes:null;
        bool rest=bind!=null && bind.Length==bones.Length && neck>=0 &&
            left>=0 && right>=0 && mesh.vertexCount==baked.Length;
        var points=rest?mesh.vertices:baked;
        var matrix=skin.transform.localToWorldMatrix;
        Vector3 Anchor(int k)=>rest?matrix.MultiplyPoint3x4(bind![k].inverse.MultiplyPoint3x4(Vector3.zero)):bones[k].position;
        var origin=left>=0 && right>=0?(Anchor(left)+Anchor(right))*.5f:
            hip>=0 && bones[hip]!=null?Anchor(hip):player.position+Vector3.up*.92f;
        var top=neck>=0?Anchor(neck):chest>=0?origin+(Anchor(chest)-origin)*1.2f:
            player.position+Vector3.up*1.52f;
        var up=top-origin;
        float length=up.magnitude;
        if(length<.01f) return;
        up/=length;
        var across=rest?Anchor(right)-Anchor(left):player.right;
        var forward=Vector3.Cross(across,up).normalized;
        if(forward.sqrMagnitude<.5f) return;
        var lateral=Vector3.Cross(up,forward);
        for(int i=0;i<visible.Length;i++)
        {
            if(!visible[i] || mask[i]!=Report.None) continue;
            var point=(matrix.MultiplyPoint3x4(points[i])-origin)/length;
            if(MotionRules.ObstructsView(Vector3.Dot(point,up),Vector3.Dot(point,lateral),Vector3.Dot(point,forward),crawling))
                visible[i]=false;
        }
    }

    void Legs(PlayerControllerB p,TraumaState b)
    {
        var skin=p.thisPlayerModel;var cam=p.gameplayCamera;
        if(skin==null || skin.sharedMesh==null || cam==null)
        {Status="LT 0.28.3 | No suit or camera";return;}
        if(!p.IsOwner || Native.Third || b.Carried || b.Terminal || b.Life.Down ||
           p.isPlayerDead || p.inVehicleAnimation || p.isClimbingLadder)
        {Status="LT 0.28.3 | Legs hidden by player state";return;}
        if(!b.Crawling && Vector3.Dot(cam.transform.forward,Vector3.down)<.12f)
        {Status="LT 0.28.3 | Look down";return;}
        if(lower==null){lower=new Mesh();lower.MarkDynamic();}
        if(indices!=null && lower.subMeshCount>indices.Length) lower.subMeshCount=indices.Length;
        skin.GetSharedMaterials(materials);
        var lost=b.State()&(b.Crawling?Report.Loss:Report.LostLegs);
        Rig.Bake(skin,lower,lost|Report.Head);
        if(boundSkin!=skin || source!=skin.sharedMesh || indices==null || cachedLoss!=lost || cachedCrawl!=b.Crawling)
        {
            boundSkin=skin;cachedCrawl=b.Crawling;cachedLoss=lost;source=skin.sharedMesh;

            for(int attempt=0;attempt<2;attempt++)
            {
                var baked=lower.vertices;
                var mask=Rig.Classify(skin,p.playerBodyAnimator,baked,attempt==1,lost);
                // Join both thighs through the original pelvis while standing.
                // Classify once in bind space to keep the belt still during a stride.
                var visible=new bool[mask.Length];
                var weights=skin.sharedMesh.isReadable?skin.sharedMesh.boneWeights:null;
                var bones=skin.bones;
                var bodyBone=new bool[bones.Length];
                var blocked=new bool[bones.Length];
                for(int j=0;j<bones.Length;j++)
                {
                    if(bones[j]==null) continue;
                    string key=bones[j].name.ToLowerInvariant();
                    blocked[j]=!MotionRules.CrawlBody(key);
                    bodyBone[j]=MotionRules.LowerTorso(key);
                }
                bool Hidden(int bone,float weight)=>
                    weight>.001f && (uint)bone<(uint)blocked.Length && blocked[bone];
                for(int j=0;j<mask.Length;j++)
                {
                    bool weighted=weights!=null && j<weights.Length;
                    if(weighted)
                    {
                        var w=weights![j];
                        if(Hidden(w.boneIndex0,w.weight0) || Hidden(w.boneIndex1,w.weight1) ||
                           Hidden(w.boneIndex2,w.weight2) || Hidden(w.boneIndex3,w.weight3)) continue;
                    }
                    if(b.Crawling)
                    {
                        visible[j]=TraceRules.CrawlVertex(mask[j],lost,true);
                        continue;
                    }
                    visible[j]=(mask[j]&Report.LostLegs&~lost)!=0;
                    if(mask[j]!=Report.None) continue;
                    if(!weighted)
                    {
                        var local=p.transform.InverseTransformPoint(skin.transform.TransformPoint(baked[j]));
                        visible[j]=local.y>.68f && local.y<1.22f && Mathf.Abs(local.x)<.225f;
                        continue;
                    }
                    int bone=weights![j].boneIndex0;
                    if((uint)bone<(uint)bodyBone.Length && bodyBone[bone]) visible[j]=true;
                }
                ExcludeGear(skin,p.transform,bones,baked,mask,visible,b.Crawling);
                waistEdges.Clear();
                var cuts=new bool[mask.Length];
                int count=0;
                indices=new int[lower.subMeshCount][];
                for(int i=0;i<indices.Length;i++)
                {
                    if(i<materials.Count && materials[i]!=null && MotionRules.Gear(materials[i].name.ToLowerInvariant()))
                    {
                        indices[i]=System.Array.Empty<int>();
                        continue;
                    }
                    var tris=lower.GetTriangles(i);var keep=new List<int>();
                    for(int j=0;j<tris.Length;j+=3)
                    {
                        int a=tris[j],c=tris[j+1],d=tris[j+2];
                        if(visible[a] && visible[c] && visible[d])
                        {keep.Add(a);keep.Add(c);keep.Add(d);}
                        else if(!b.Crawling)
                        {
                            // Each discarded triangle with two retained vertices
                            // contributes one edge of the opening, even across UV seams.
                            int x=visible[a]?a:c,y=visible[d]?d:c;
                            if(x!=y && visible[x] && visible[y] && mask[x]==Report.None && mask[y]==Report.None)
                            {waistEdges.Add(x);waistEdges.Add(y);}
                        }
                        else if(((mask[a]|mask[c]|mask[d])&lost)!=0)
                            cuts[a]=cuts[c]=cuts[d]=true;
                    }
                    indices[i]=keep.ToArray();
                    count+=keep.Count/3;
                }
                Debug.Log($"[LT legs] {skin.name} triangles={count} missing={lost} camera={cam.cullingMask}");
                triangles=count;
                GeometryIndex.Collect(indices,visible,used);
                SelectPoints(mask,baked,skin.transform,p.transform);
                seams=lost==0?null:new SuitEdges(baked,indices,cuts);
                thighs.Clear();
                if(seams!=null) thighs.Bind(skin,lost,seams,baked);
                if(count>0) break;
            }
        }
        if(indices==null) return;
        for(int i=0;i<indices.Length;i++) lower!.SetTriangles(indices[i],i,false);
        int layer=0;
        while(layer<32 && (cam.cullingMask&(1<<layer))==0) layer++;
        if(layer==32){Status="LT 0.28.3 | Empty camera mask";return;}
        var matrix=skin.transform.localToWorldMatrix;
        int draws=0;
        if(b.Crawling)
        {
            // Keep the entire shoulder seam. Ease nearby cloth down around
            // the eye when the wall probe has shortened the camera offset.
            lower.GetVertices(pose);
            var inverse=skin.transform.worldToLocalMatrix;
            var eye=cam.transform.position;
            float clearance=Mathf.Max(.11f,cam.nearClipPlane+.035f);
            foreach(int j in used)
            {
                var offset=matrix.MultiplyPoint3x4(pose[j])-eye;
                if(offset.y<=-clearance) continue;
                float horizontal=Mathf.Sqrt(offset.x*offset.x+offset.z*offset.z);
                float blend=1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(clearance,clearance+.12f,horizontal));
                pose[j]+=inverse.MultiplyVector(Vector3.down*((offset.y+clearance)*blend));
            }
            lower.SetVertices(pose);
            lower.RecalculateBounds();
        }
        else
        {
            // Move the lining with the same deformed belt vertices.
            lower.GetVertices(pose);
            var inverse=skin.transform.worldToLocalMatrix;
            var origin=p.transform.position;
            var forward=p.transform.forward;
            var eyeOffset=Vector3.ProjectOnPlane(cam.transform.position-origin,Vector3.up);
            var shoe=Vector3.ClampMagnitude(eyeOffset+forward*.07f,.26f);
            var waist=eyeOffset-forward*.135f;
            var eye=cam.transform;
            var downEdge=cam.ViewportPointToRay(new Vector3(.5f,0,0)).direction;
            float slope=Vector3.Dot(downEdge,eye.up)/Mathf.Max(.1f,Vector3.Dot(downEdge,eye.forward));
            float height=Mathf.Max(.6f,eye.position.y-origin.y);
            foreach(int j in used)
            {
                var point=matrix.MultiplyPoint3x4(pose[j]);
                float t=BoneNames.Waist(point.y-origin.y);
                // Tuck the shoulder/neck opening below the visor even at high FOV.
                var shift=Vector3.Lerp(shoe,waist,t);
                float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.81f,.96f,(point.y-origin.y)/height));
                var relative=point+shift-eye.position;
                float limit=slope*Mathf.Max(.1f,Vector3.Dot(relative,eye.forward))-.055f;
                shift+=eye.up*(Mathf.Min(0,limit-Vector3.Dot(relative,eye.up))*blend);
                pose[j]+=inverse.MultiplyVector(shift);
            }
            lower.SetVertices(pose);
            lower.RecalculateBounds();
        }
        if(!b.Crawling) DrawLining(matrix,layer,cam);
        thighs.Draw(lower,matrix,layer,cam);
        if(seams!=null && seams.Count>0)
        {
            lower.subMeshCount=indices.Length+1;
            capSurface.Apply(lower,seams,indices.Length);
            var fabric=BloodArt.Cap();
            if(fabric!=null) Graphics.DrawMesh(lower,matrix,fabric,layer,cam,indices.Length,null,ShadowCastingMode.Off,true);
        }
        for(int i=0;i<indices.Length && materials.Count>0;i++)
        {
            var material=materials[Mathf.Min(i,materials.Count-1)];
            if(indices[i].Length==0 || material==null) continue;
            Graphics.DrawMesh(lower,matrix,material,layer,cam,i,null,ShadowCastingMode.Off,true);
            draws++;
        }
        if(b.Crawling && draws>0) Native.HideCrawlSleeves(p);
        var trails=Plugin.Instance?.trails;
        if(!b.Crawling && trails!=null && trails.LocalWear(p,out var chart,out float soil))
        {
            lower.GetVertices(pose);
            for(int i=0;i<suitPoints.Length;i++)
            {
                int j=suitPoints[i];
                if((uint)j>=(uint)pose.Count) continue;
                var site=(Site)i;
                var grade=chart[site];
                if(grade==0 && (chart.Any || site!=Site.Abdomen)) continue;
                var pt=matrix.MultiplyPoint3x4(pose[j]);
                var n=(cam.transform.position-pt).normalized;
                var rot=Quaternion.FromToRotation(Vector3.up,n);
                if(soil>.03f) trails.Draw(Print.Drop,pt+n*.006f,rot,.88f*Mathf.Sqrt(soil),BloodArt.Shade(.85f),layer,cam);
                if(grade!=0) trails.Draw(Print.Tear,pt+n*.01f,rot,.52f+.12f*(int)grade,0x331A13,layer,cam);
            }
        }
        if(Diagnostic && Time.unscaledTime>=nextDiagnostic)
        {
            nextDiagnostic=Time.unscaledTime+.25f;
            int inside=0,total=0;
            lower.GetVertices(pose);
            var verts=pose;
            foreach(var group in indices)
                for(int i=0;i<group.Length;i+=15)
                {
                    var v=cam.WorldToViewportPoint(matrix.MultiplyPoint3x4(verts[group[i]]));
                    total++;
                    if(v.z>cam.nearClipPlane && v.z<cam.farClipPlane && v.x>=0 && v.x<=1 && v.y>=0 && v.y<=1) inside++;
                }
            Status=$"LT 0.28.3 | {skin.name} | {triangles} tris | draws {draws} | in view {inside}/{total} | layer {layer}";
        }
    }

    internal void After(PlayerControllerB? owner,TraumaState body,FieldSession field)
    {
        if(owner==null) return;
        if(Diagnostic)
        {
            if(frames.Add(Time.unscaledDeltaTime)) Debug.Log($"[LT frame] {Performance} | {Status}");
        }
        else frames.Reset();
        Legs(owner,body);
        foreach(var p in StartOfRound.Instance.allPlayerScripts)
        {
            if(p==null) continue;
            var flags=p==owner?body.State():field.Read(p.actualClientId);
            if(p.isPlayerControlled && !p.isPlayerDead && (flags&(Report.LostLegs|Report.Prone))!=0 &&
               (flags&(Report.Down|Report.Head))==0 && !field.Passenger(p.actualClientId,out _)) Crawl(p);
            else tracks.Remove(p);
        }
    }
    internal void Clear()
    {
        eyes.Update(0,0,false);generation++;pending=false;adapt=next=0;luminance=.35f;
        if(volume!=null) Object.Destroy(volume.gameObject);
        if(aberration!=null) Object.Destroy(aberration);
        aberration=null;
        if(tunnel!=null) Object.Destroy(tunnel);
        if(bloom!=null) Object.Destroy(bloom);
        if(blur!=null) Object.Destroy(blur);
        if(color!=null) Object.Destroy(color);
        if(profile!=null) Object.Destroy(profile);
        if(probe!=null) Object.Destroy(probe);
        materials.Clear();Diagnostic=false;frames.Reset();nextDiagnostic=0;
        thighs.Clear();boundSkin=null;
        if(lining!=null) Object.Destroy(lining);
        if(liningMaterial!=null) Object.Destroy(liningMaterial);
        lining=null;liningMaterial=null;waistEdges.Clear();
        if(lower!=null) Object.Destroy(lower);
        foreach(var clip in sounds.Values) if(clip!=null) Object.Destroy(clip);
        if(heartbeat!=null) { heartbeat.Stop(); Object.Destroy(heartbeat); heartbeat=null; }
        sounds.Clear();scan=nextBeat=threat=0;
        tracks.Clear();seams=null;indices=null;source=null;volume=null;profile=null;probe=null;lower=null;color=null;
    }
}
