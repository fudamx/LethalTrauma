using System.Collections.Generic;
using GameNetcodeStuff;
using UnityEngine;
using Object = UnityEngine.Object;

namespace LethalTrauma;

// Keep the normal Update order for restoring transforms before animation.
[DefaultExecutionOrder(10000)]
internal sealed class LatePoseDriver : MonoBehaviour
{
    internal Plugin? plugin;
    void LateUpdate()
    {
        if(plugin==null || !plugin.isActiveAndEnabled) return;
        plugin.RenderFrame();
    }
}

public sealed partial class Plugin
{
    partial void BeginView()
    {
        RespiratoryRig.ApplyFrame();
        if(owner!=null) HeadMotion.Apply(owner);
    }
    partial void EndView()=>ClampView();
    partial void InstallLatePose()=>gameObject.AddComponent<LatePoseDriver>().plugin=this;
}

internal static partial class MovementHook
{
    static partial void Assist(PlayerControllerB player,ref float speed)
    {
        var input=player.moveInputVector;
        if(input.sqrMagnitude<.0001f || player.thisController==null || !player.thisController.isGrounded) return;
        var t=player.transform;
        if(!SolidSurface.Cast(t.position+Vector3.up*.32f,Vector3.down,out var hit,.7f)) return;
        var direction=(t.forward*input.y+t.right*input.x).normalized;
        var downhill=Vector3.ProjectOnPlane(hit.normal,Vector3.up).normalized;
        speed*=MotionRules.Downhill(Vector3.Dot(direction,downhill),hit.normal.y);
    }
}

internal sealed partial class Rig
{
    // BakeMesh supplies UVs, submeshes and tangents. Use the actual bind
    // matrices for positions on readable suits, independent of the LOD pivot.
    sealed class Pose
    {
        internal readonly Mesh original;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind, matrices;
        readonly BoneWeight[] weights;
        readonly Vector3[] rest, result;
        readonly List<Vector3> buffer=new();
        bool reported;
        internal readonly List<(Transform bone,Report side)> branches=new();
        internal readonly List<(Transform bone,Vector3 scale)> saved=new();
        internal Pose(SkinnedMeshRenderer skin)
        {
            original=skin.sharedMesh;
            bones=skin.bones;
            var visited=new HashSet<Transform>();
            foreach(var root in bones)
            {
                if(root==null || root.name.ToLowerInvariant().Contains("shoulder")) continue;
                var side=BoneNames.Match(root.name,Limb.Head)?Report.Head:BoneNames.Sleeve(root.name);
                if(side==0) continue;
                foreach(var child in root.GetComponentsInChildren<Transform>(true))
                    if(visited.Add(child)) branches.Add((child,side));
            }
            matrices=new Matrix4x4[bones.Length];
            bind=original.isReadable?original.bindposes:System.Array.Empty<Matrix4x4>();
            weights=original.isReadable?original.boneWeights:System.Array.Empty<BoneWeight>();
            rest=original.isReadable?original.vertices:System.Array.Empty<Vector3>();
            result=new Vector3[rest.Length];
        }
        internal bool Rest(Transform bone,out Quaternion rotation)
        {
            rotation=Quaternion.identity;
            if(bind.Length!=bones.Length) return false;
            int child=System.Array.IndexOf(bones,bone),parent=System.Array.IndexOf(bones,bone.parent);
            if(child<0 || parent<0) return false;
            rotation=(bind[parent]*bind[child].inverse).rotation;
            return true;
        }
        // On the generic suit there may be no individual finger bones.
        // Measure the wide axis of the glove in wrist bind space, independent
        // of the current forearm twist or the orientation of the first frame.
        internal bool Glove(Transform hand,ref Vector3 fingers,ref Vector3 inward)
        {
            int k=System.Array.IndexOf(bones,hand);
            if(k<0 || k>=bind.Length || weights.Length!=rest.Length) return false;
            Vector3 sum=Vector3.zero;
            int count=0;
            for(int j=0;j<weights.Length;j++)
            {
                if(weights[j].boneIndex0!=k) continue;
                sum+=bind[k].MultiplyPoint3x4(rest[j]);
                count++;
            }
            if(count<6 || sum.sqrMagnitude<1e-6f) return false;
            var axis=fingers.sqrMagnitude>1e-6f?fingers.normalized:sum.normalized;
            var u=Vector3.Cross(axis,Mathf.Abs(axis.y)<.9f?Vector3.up:Vector3.forward).normalized;
            var v=Vector3.Cross(axis,u);
            float xx=0,xy=0,yy=0;
            for(int j=0;j<weights.Length;j++)
            {
                if(weights[j].boneIndex0!=k) continue;
                var point=bind[k].MultiplyPoint3x4(rest[j]);
                float x=Vector3.Dot(point,u),y=Vector3.Dot(point,v);
                xx+=x*x;xy+=x*y;yy+=y*y;
            }
            float angle=.5f*Mathf.Atan2(2*xy,xx-yy);
            var width=u*Mathf.Cos(angle)+v*Mathf.Sin(angle);
            // The thumb protrudes from the inner edge of the glove.
            float lo=0,hi=0;
            for(int j=0;j<weights.Length;j++)
            {
                if(weights[j].boneIndex0!=k) continue;
                float x=Vector3.Dot(width,bind[k].MultiplyPoint3x4(rest[j]));
                lo=Mathf.Min(lo,x);hi=Mathf.Max(hi,x);
            }
            if(fingers.sqrMagnitude<1e-6f) fingers=axis;
            inward=(inward.sqrMagnitude>1e-6f?Vector3.Dot(width,inward)<0:hi < -lo)?-width:width;
            return true;
        }
        Vector3 Point(int i,float w,Vector3 v)
        {
            if(w<=0 || (uint)i>=(uint)matrices.Length) return Vector3.zero;
            return matrices[i].MultiplyPoint3x4(v)*w;
        }
        internal void Write(SkinnedMeshRenderer skin,Mesh mesh)
        {
            skin.BakeMesh(mesh,true);
            var t=skin.transform;
            var inverse=t.worldToLocalMatrix;
            bool readable=rest.Length>0 && rest.Length==mesh.vertexCount && weights.Length==rest.Length &&
                bind.Length==bones.Length && bones.Length>0;
            if(readable)
            {
                for(int j=0;j<bones.Length;j++)
                {
                    if(bones[j]==null){readable=false;break;}
                    matrices[j]=inverse*bones[j].localToWorldMatrix*bind[j];
                }
            }
            if(readable)
            {
                for(int i=0;i<rest.Length;i++)
                {
                    var v=rest[i];var w=weights[i];
                    result[i]=Point(w.boneIndex0,w.weight0,v)+Point(w.boneIndex1,w.weight1,v)
                        +Point(w.boneIndex2,w.weight2,v)+Point(w.boneIndex3,w.weight3,v);
                }
                mesh.vertices=result;
            }
            else
            {
                // With useScale=true the baked positions already contain scale.
                mesh.GetVertices(buffer);
                var frame=Matrix4x4.TRS(t.position,t.rotation,Vector3.one);
                var root=skin.rootBone;
                if(root!=null && buffer.Count>0)
                {
                    var centre=Vector3.zero;
                    for(int i=0;i<buffer.Count;i++) centre+=buffer[i];
                    centre/=buffer.Count;
                    if((frame.MultiplyPoint3x4(centre)-root.position).sqrMagnitude>6.25f)
                    {
                        var alt=Matrix4x4.TRS(root.position,root.rotation,Vector3.one);
                        if((alt.MultiplyPoint3x4(centre)-root.position).sqrMagnitude<2.25f) frame=alt;
                    }
                }
                var correction=inverse*frame;
                for(int i=0;i<buffer.Count;i++) buffer[i]=correction.MultiplyPoint3x4(buffer[i]);
                mesh.SetVertices(buffer);
            }
            mesh.RecalculateBounds();
            if(!reported)
            {
                reported=true;
                Debug.Log($"[LT pose] {skin.name} bind={readable} bones={bones.Length} centre={t.TransformPoint(mesh.bounds.center)} root={skin.rootBone?.position}");
            }
        }
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SkinnedMeshRenderer,Pose> posesBySkin=new();
    internal static void Bake(SkinnedMeshRenderer skin,Mesh mesh,Report missing=Report.None)
    {
        if(!posesBySkin.TryGetValue(skin,out var pose) || pose.original!=skin.sharedMesh)
        {
            posesBySkin.Remove(skin);
            pose=new Pose(skin);
            posesBySkin.Add(skin,pose);
        }
        if((missing&(Report.LostArms|Report.Head))==0){pose.Write(skin,mesh);return;}
        // Collapse the entire arm chain only for this render snapshot. Restore
        // sockets and any custom bone scales before the next game callback.
        try
        {
            foreach(var entry in pose.branches)
            {
                if((entry.side&missing)==0 || entry.bone==null) continue;
                pose.saved.Add((entry.bone,entry.bone.localScale));
                entry.bone.localScale=Vector3.zero;
            }
            pose.Write(skin,mesh);
        }
        finally
        {
            for(int i=pose.saved.Count-1;i>=0;i--)
                if(pose.saved[i].bone!=null) pose.saved[i].bone.localScale=pose.saved[i].scale;
            pose.saved.Clear();
        }
    }

    internal static Report[] Classify(SkinnedMeshRenderer skin,Animator? animator,Vector3[] verts,bool geometric=false,Report missing=Report.None)
    {
            var bones=skin.bones;
            var flags=new Report[bones.Length];
            for(int i=0;i<5;i++)
            {
                Transform? root=null;
                if(animator!=null && animator.isHuman)
                {
                    var human=animator.GetBoneTransform(Humanoid[i]);
                    if(human!=null && System.Array.IndexOf(bones,human)>=0) root=human;
                }
                if(root==null) foreach(var b in bones)
                    if(b!=null && BoneNames.Match(b.name,(Limb)i) && !b.name.ToLowerInvariant().Contains("shoulder"))
                    {root=b;break;}
                if(root==null) continue;
                for(int j=0;j<bones.Length;j++)
                    if(bones[j]!=null && bones[j].IsChildOf(root)) flags[j]=TraumaState.Flag((Limb)i);
            }
            var labels=new Report[verts.Length];
            var weights=!geometric && skin.sharedMesh.isReadable?skin.sharedMesh.boneWeights:null;

            var parents=new int[bones.Length];
            for(int j=0;j<bones.Length;j++) parents[j]=bones[j]==null?-1:System.Array.IndexOf(bones,bones[j].parent);
            bool weighted=weights!=null && weights.Length==verts.Length;
            var axes=new List<(Vector3 start,Vector3 axis,float inv,int label)>();
            if(!weighted)
                for(int j=0;j<bones.Length;j++)
                {
                    var b=bones[j];
                    if(b==null || b.parent==null) continue;
                    var start=b.parent.position;
                    var axis=b.position-start;
                    int parent=parents[j];
                    int label=parent>=0 && flags[parent]!=flags[j] && flags[j]!=Report.Head?parent:j;
                    axes.Add((start,axis,1/Mathf.Max(.00001f,axis.sqrMagnitude),label));
                }
            var matrix=skin.transform.localToWorldMatrix;
            for(int i=0;i<verts.Length;i++)
            {
                int index=-1;
                if(weights!=null && weights.Length==verts.Length) index=weights[i].boneIndex0;
                else
                {
                    var pt=matrix.MultiplyPoint3x4(verts[i]);
                    float best=float.MaxValue;
                    foreach(var line in axes)
                    {
                        var u=pt-line.start;
                        float dist=(u-line.axis*Mathf.Clamp01(Vector3.Dot(u,line.axis)*line.inv)).sqrMagnitude;
                        if(dist<best){best=dist;index=line.label;}
                    }
                }
                Report segment=index<0 || index>=flags.Length?Report.None:flags[index];
                if(weighted && (missing&Report.LostArms)!=0)
                {
                    var w=weights![i];
                    Report Influence(int k,float weight)=>weight>.001f && (uint)k<(uint)flags.Length?
                        flags[k]&missing&Report.LostArms:Report.None;
                    var cut=Influence(w.boneIndex0,w.weight0)|Influence(w.boneIndex1,w.weight1)|
                        Influence(w.boneIndex2,w.weight2)|Influence(w.boneIndex3,w.weight3);
                    if(cut!=0) segment=cut;
                }
                labels[i]=segment;
            }
            // Use one transverse boundary for both sides of the hip cut.
            // Dominant skin weights alone include a pointed flap of trousers.
            if(weighted)
            {
                var bind=skin.sharedMesh.bindposes;
                var rest=skin.sharedMesh.vertices;
                if(bind.Length==bones.Length && rest.Length==labels.Length)
                foreach(bool left in new[]{true,false})
                {
                    string suffix=left?".L":".R";
                    int hip=System.Array.FindIndex(bones,t=>t!=null && t.name=="thigh"+suffix);
                    int knee=System.Array.FindIndex(bones,t=>t!=null && t.name=="shin"+suffix);
                    if(hip<0 || knee<0) continue;
                    var origin=bind[hip].inverse.MultiplyPoint3x4(Vector3.zero);
                    var axis=bind[knee].inverse.MultiplyPoint3x4(Vector3.zero)-origin;
                    if(axis.sqrMagnitude<.00001f) continue;
                    var leg=left?Report.LostLeftLeg:Report.LostRightLeg;
                    for(int i=0;i<labels.Length;i++)
                        if(labels[i]==leg && Vector3.Dot(rest[i]-origin,axis)<MotionRules.ThighCut*axis.sqrMagnitude)
                            labels[i]=Report.None;
                }
            }
            if(!weighted)
            {
                foreach(var thigh in bones)
                {
                    if(thigh==null || (thigh.name!="thigh.L" && thigh.name!="thigh.R")) continue;
                    bool left=thigh.name=="thigh.L";
                    var shin=thigh.Find(left?"shin.L":"shin.R");
                    if(shin==null) continue;
                    var axis=shin.position-thigh.position;
                    var leg=left?Report.LostLeftLeg:Report.LostRightLeg;
                    for(int i=0;i<labels.Length;i++)
                        if(labels[i]==leg && Vector3.Dot(matrix.MultiplyPoint3x4(verts[i])-thigh.position,axis)
                            <MotionRules.ThighCut*axis.sqrMagnitude) labels[i]=Report.None;
                }
            }
            return labels;
    }

    // Keep bind poses and bone scales untouched, including shared shoulder/harness influences.
    private sealed class Skin
    {
        internal readonly Report State;
        internal readonly Mesh Mesh;
        internal readonly Mesh Cut;
        internal readonly bool[] Torso;
        readonly int[][] triangles;
        readonly SuitEdges seams;
        readonly ThighCaps thighs=new();
        readonly CapSurface capSurface=new();

        readonly MeshRenderer? proxy;
        bool suppressed;
        int lastExternalFrame=-100;
        float lastSeen;
        bool fallback;
        internal bool Matches(Mesh m)=>m==Mesh || m==Cut;
        internal Skin(SkinnedMeshRenderer skin, Animator? animator, Report state)
        {
            State=state;
            Mesh=skin.sharedMesh;
            Cut=new Mesh();
            Cut.MarkDynamic();
            Rig.Bake(skin,Cut);
            var verts=Cut.vertices;
            var segments=Classify(skin,animator,verts,false,state);
            Torso=new bool[verts.Length];
            var removed=new bool[verts.Length];
            for(int i=0;i<verts.Length;i++)
            {
                Torso[i]=segments[i]==Report.None;
                removed[i]=(segments[i]&state)!=0;
            }
            int hiddenCount=System.Array.FindAll(removed,x=>x).Length;
            if(BoneNames.InvalidMask(removed.Length,hiddenCount,animator==null,state))
            {
                Debug.LogWarning($"[LT model] {skin.name} rejected mask {hiddenCount}/{removed.Length}, keeping suit");
                System.Array.Clear(removed,0,removed.Length);
            }
            var cuts=new bool[verts.Length];
            triangles=new int[Cut.subMeshCount][];
            for(int i=0;i<triangles.Length;i++)
            {
                var src=Cut.GetTriangles(i);
                var kept=new List<int>(src.Length);
                for(int j=0;j<src.Length;j+=3)
                {
                    int a=src[j],b=src[j+1],c=src[j+2];
                    if(removed[a] || removed[b] || removed[c])
                    {
                        cuts[a]=cuts[b]=cuts[c]=true;
                        continue;
                    }
                    kept.Add(a);kept.Add(b);kept.Add(c);
                }
                triangles[i]=kept.ToArray();
                Cut.SetTriangles(triangles[i],i,false);
            }
            seams=new SuitEdges(verts,triangles,cuts);
            thighs.Bind(skin,state,seams,verts);
            Debug.Log($"[LT model] {skin.name} mesh={Mesh.name} vertices={verts.Length} hidden={System.Array.FindAll(removed,x=>x).Length} state={state} readable={Mesh.isReadable}");
            {
                var obj=new GameObject("LT clipped suit");
                obj.transform.SetParent(skin.transform,false);
                obj.layer=skin.gameObject.layer;
                obj.AddComponent<MeshFilter>().sharedMesh=Cut;
                proxy=obj.AddComponent<MeshRenderer>();
                RefreshSuit(skin);
                proxy.enabled=false;
                mirrors[skin]=this;
            }
        }
        readonly List<Material> currentSuit=new();
        readonly List<Material> previousSuit=new();
        void RefreshSuit(SkinnedMeshRenderer skin)
        {
                skin.GetSharedMaterials(currentSuit);
                if(previousSuit.Count>0 && System.Linq.Enumerable.SequenceEqual(currentSuit,previousSuit)) return;
                previousSuit.Clear();previousSuit.AddRange(currentSuit);
                var mats=new List<Material>(currentSuit);
                if(seams.Count>0)
                {
                    while(mats.Count>triangles.Length) mats.RemoveAt(mats.Count-1);
                    while(mats.Count<triangles.Length) mats.Add(skin.sharedMaterial);
                    mats.Add(BloodArt.Cap()??skin.sharedMaterial);
                }
                proxy!.sharedMaterials=mats.ToArray();
        }
        internal bool Render(SkinnedMeshRenderer skin,bool external=false)
        {
            if(proxy==null || skin==null) return false;
            RefreshSuit(skin);
            if(!external && (!skin.enabled || skin.forceRenderingOff)) return false;
            if(external)
            {
                if(Time.frameCount-lastExternalFrame>1) { lastSeen=Time.time; fallback=false; }
                lastExternalFrame=Time.frameCount;
                if(fallback && !proxy.isVisible && !skin.isVisible && Time.time-lastSeen<1f) return false;
                if(fallback) { fallback=false; lastSeen=Time.time; }
                if(proxy.isVisible) lastSeen=Time.time;
                if(Time.time-lastSeen>.4f)
                {
                    Debug.LogWarning("[LT F3] Clipped suit culled, switching to full suit");
                    fallback=true;
                    proxy.enabled=false;
                    return false;
                }
            }
            if(Cut.subMeshCount!=triangles.Length) Cut.subMeshCount=triangles.Length;
            Rig.Bake(skin,Cut,State&Report.LostArms);
            if(seams.Count>0)
            {
                Cut.subMeshCount=triangles.Length+1;
                capSurface.Apply(Cut,seams,triangles.Length);
            }
            for(int i=0;i<triangles.Length;i++) Cut.SetTriangles(triangles[i],i,false);
            Cut.RecalculateBounds();
            if(external)
            {
                var t=proxy.transform;
                if(t.parent!=null) t.SetParent(null,false);
                t.SetPositionAndRotation(skin.transform.position,skin.transform.rotation);
                t.localScale=skin.transform.lossyScale;
                Cut.RecalculateBounds();
                if(Cut.vertexCount==0 || Cut.bounds.size.sqrMagnitude<.000001f) return false;
                proxy.localBounds=new Bounds(Cut.bounds.center,Cut.bounds.size+Vector3.one*2f);
                proxy.forceRenderingOff=false;
                proxy.gameObject.SetActive(true);
            }
            else if(proxy.transform.parent!=skin.transform)
            {
                proxy.transform.SetParent(skin.transform,false);
                proxy.transform.localPosition=Vector3.zero;
                proxy.transform.localRotation=Quaternion.identity;
                proxy.transform.localScale=Vector3.one;
            }
            proxy.gameObject.layer=external?0:skin.gameObject.layer;
            proxy.shadowCastingMode=external?UnityEngine.Rendering.ShadowCastingMode.On:skin.shadowCastingMode;
            thighs.Draw(Cut,skin.transform.localToWorldMatrix,proxy.gameObject.layer,null);
            proxy.enabled=true;
            if(!skin.forceRenderingOff){skin.forceRenderingOff=true;suppressed=true;}
            return proxy.gameObject.activeInHierarchy && proxy.enabled && !proxy.forceRenderingOff;
        }
        internal void EndFrame()
        {
            if(proxy!=null && lastExternalFrame==Time.frameCount-1 && !Native.Third) proxy.enabled=false;
        }
        internal void Reset(SkinnedMeshRenderer skin)
        {
            if(proxy!=null && lastExternalFrame!=Time.frameCount-1) proxy.enabled=false;
            if(suppressed && skin!=null) skin.forceRenderingOff=false;
            suppressed=false;
        }
        internal void Restore(SkinnedMeshRenderer skin)
        {
            Reset(skin);

            mirrors.Remove(skin!);
            if(proxy!=null) Object.Destroy(proxy.gameObject);
            thighs.Clear();
            Object.Destroy(Cut);
        }
    }
    static readonly Dictionary<SkinnedMeshRenderer,Skin> mirrors=new();
    static bool failedExternal;
    internal static bool External(SkinnedMeshRenderer mesh)
    {
        if(!mirrors.TryGetValue(mesh,out var skin)) return false;
        try { return skin.Render(mesh,true); }
        catch(System.Exception ex)
        {
            if(!failedExternal) Debug.LogWarning("[LT F3] Using full suit fallback: "+ex.Message);
            failedExternal=true;
            return false;
        }
    }
    private static readonly HumanBodyBones[] Humanoid = {
        HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg,
        HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.Head
    };
    private readonly Dictionary<SkinnedMeshRenderer,Skin> skins = new();
    private readonly HashSet<SkinnedMeshRenderer> seen = new();
    private readonly List<SkinnedMeshRenderer> old = new();
    private readonly Dictionary<DeadBodyInfo,SkinnedMeshRenderer[]> corpses = new();
    private readonly List<(Transform t,Vector3 position,Quaternion rotation)> poses = new();

    readonly Spiral spiral=new();

    private SkinnedMeshRenderer? hiddenSleeves;
    SkinnedMeshRenderer? sleeveRenderer;
    Transform[]? originalBones;
    Transform? folded;
    Report sleeveState;
    Mesh? sleeveMesh;

    void ResetSleeves()
    {
        if(sleeveRenderer!=null && originalBones!=null && folded!=null)
        {
            var bones=sleeveRenderer.bones;
            if(bones.Length==originalBones.Length)
            {
                for(int i=0;i<bones.Length;i++)
                    if(bones[i]==folded) bones[i]=originalBones[i];
                sleeveRenderer.bones=bones;
            }
        }
        if(folded!=null) Object.Destroy(folded.gameObject);
        folded=null;originalBones=null;sleeveRenderer=null;sleeveMesh=null;sleeveState=0;
    }

    // Only change the missing side's renderer bindings. The original skeleton
    // and all item sockets keep their vanilla animations and transforms.
    void Sleeves(PlayerControllerB? owner,Report loss)
    {
        var skin=owner==null?null:owner.thisPlayerModelArms;
        loss&=Report.LostArms;
        if(skin==null || owner==null || owner.isPlayerDead || !owner.isPlayerControlled || loss==0)
        {ResetSleeves();return;}
        if(loss==Report.LostArms)
        {
            ResetSleeves();
            if(!skin.forceRenderingOff){hiddenSleeves=skin;skin.forceRenderingOff=true;}
            return;
        }
        if(skin==sleeveRenderer && sleeveMesh==skin.sharedMesh && sleeveState==loss && folded!=null) return;
        ResetSleeves();
        var bones=skin.bones;
        Transform? left=null,right=null;
        foreach(var b in bones)
        {
            if(b==null) continue;
            var side=BoneNames.Sleeve(b.name);
            if(side==Report.LostLeftArm && (left==null || left.IsChildOf(b))) left=b;
            if(side==Report.LostRightArm && (right==null || right.IsChildOf(b))) right=b;
        }
        if(left==null || right==null || left.IsChildOf(right) || right.IsChildOf(left)) return;
        var missing=loss==Report.LostLeftArm?left:right;
        var intact=missing==left?right:left;
        int changed=0,remaining=0;
        foreach(var bone in bones)
        {
            if(bone==null) continue;
            if(bone.IsChildOf(missing)) changed++;
            if(bone.IsChildOf(intact)) remaining++;
        }
        if(!BoneNames.CanMaskSleeve(loss,changed,remaining)) return;
        originalBones=(Transform[])bones.Clone();
        sleeveRenderer=skin;sleeveMesh=skin.sharedMesh;sleeveState=loss;
        folded=new GameObject("LT sleeve anchor").transform;
        folded.SetParent(missing,false);
        folded.localScale=Vector3.zero;
        for(int i=0;i<bones.Length;i++)
            if(bones[i]!=null && bones[i].IsChildOf(missing)) bones[i]=folded;
        skin.bones=bones;
        Debug.Log($"[LT sleeves] {loss} folded={changed} animated={remaining}");
    }

    private readonly Dictionary<Animator,Transform?[]> reach = new();

    private static Transform?[] ArmBones(PlayerControllerB player,Animator animator)
    {
        if (animator.isHuman)
            return new Transform?[] {
                animator.GetBoneTransform(HumanBodyBones.LeftUpperArm),
                animator.GetBoneTransform(HumanBodyBones.LeftLowerArm),
                animator.GetBoneTransform(HumanBodyBones.LeftHand),
                animator.GetBoneTransform(HumanBodyBones.RightUpperArm),
                animator.GetBoneTransform(HumanBodyBones.RightLowerArm),
                animator.GetBoneTransform(HumanBodyBones.RightHand)
            };
        var bones = new Transform?[6];
        foreach (var t in player.thisPlayerModel.rootBone.GetComponentsInChildren<Transform>())
        {
            string key = t.name.ToLowerInvariant().Replace("_","").Replace(".","");
            for (int i=0;i<2;i++)
            {
                string side=i==0 ? "l" : "r";
                if (key=="arm"+side+"upper" || key=="upperarm"+side) bones[i*3]=t;
                if (key=="arm"+side+"lower" || key=="lowerarm"+side || key=="forearm"+side) bones[i*3+1]=t;
                if (key=="hand"+side) bones[i*3+2]=t;
            }
        }
        return bones;
    }

    private sealed class Stride
    {
        internal Vector3 last;
        internal float phase,weight,coast;
        internal CrawlPattern pattern;
        internal readonly CrawlMotor remote=new();
        internal int frame;
    }
    private readonly Dictionary<PlayerControllerB,Stride> strides=new();
    private Stride Advance(PlayerControllerB p,Report lost)
    {
        if(!strides.TryGetValue(p,out var cycle)) strides[p]=cycle=new Stride();
        var pos=p.transform.localPosition;
        var delta=pos-cycle.last;
        delta.y=0;
        float dt=Mathf.Max(.001f,Time.deltaTime);
        float distance=cycle.frame==Time.frameCount-1 && delta.magnitude<.8f?delta.magnitude:0f;
        cycle.frame=Time.frameCount;
        cycle.last=pos;
        cycle.pattern=new CrawlPattern(lost);
        if(cycle.pattern.Style==CrawlStyle.Prone)
        {
            cycle.phase=(cycle.phase+Mathf.Min(distance*6.8f,dt*8f))%(Mathf.PI*2);
            cycle.weight=Mathf.MoveTowards(cycle.weight,Mathf.Clamp01(distance/(dt*.48f)),dt*6f);
            return cycle;
        }
        var motor=Plugin.StateFor(p)?.Motor;
        if(motor==null)
        {
            // Remote packets contain displacement but no input. Bridge the
            // quiet half of the stroke instead of freezing at every pause.
            cycle.coast=distance>.0003f?.52f/cycle.pattern.Frequency:cycle.coast-dt;
            motor=cycle.remote;
            motor.Step(lost,Time.frameCount,dt,cycle.coast>0);
        }
        cycle.phase=motor.Phase;
        cycle.weight=motor.Weight;
        return cycle;
    }
    readonly Dictionary<Transform,Quaternion> palms=new();
    // Map the knuckles and thumb to a local frame once per hand. The thumb
    // points inward on a planted hand, so the cross product changes sides.
    readonly List<(Transform hand,Quaternion rotation)> wristTargets=new();
    static Quaternion PalmFrame(Transform hand,Transform fore,bool left,Pose? pose)
    {
        Vector3 fingers=Vector3.zero,thumb=Vector3.zero,index=Vector3.zero,little=Vector3.zero;
        foreach(Transform child in hand)
        {
            string key=child.name.ToLowerInvariant();
            var point=hand.InverseTransformDirection(child.position-hand.position);
            if(key.Contains("thumb")) thumb=point;
            else if(key.Contains("finger") || key.Contains("index") || key.Contains("middle") ||
                key.Contains("ring") || key.Contains("pinky") || key.Contains("little"))
            {
                fingers+=point;
                if(key.Contains("index")) index=point;
                if(key.Contains("pinky") || key.Contains("little")) little=point;
            }
        }
        var inward=index.sqrMagnitude>0 && little.sqrMagnitude>0?index-little:thumb;
        // A curled thumb alone is not a reliable palm plane. Prefer the
        // glove width unless both outer knuckles are available.
        if(index.sqrMagnitude<1e-6f || little.sqrMagnitude<1e-6f ||
            Vector3.Cross(fingers,inward).sqrMagnitude<1e-10f)
            pose?.Glove(hand,ref fingers,ref inward);
        if(fingers.sqrMagnitude<1e-6f)
            fingers=hand.InverseTransformDirection(hand.position-fore.position);
        // Blender metarig uses local Y along the fingers and X across the palm.
        if(Vector3.Cross(fingers.normalized,inward.normalized).sqrMagnitude<.001f)
            inward=(Mathf.Abs(fingers.normalized.x)<.9f?Vector3.right:Vector3.forward)*(left?1:-1);
        // The metarig glove plane has opposite winding to the humanoid fallback.
        var palm=Vector3.Cross(fingers,inward)*(left?1:-1);
        if(hand.name!="hand.L" && hand.name!="hand.R") palm=-palm;
        return Quaternion.LookRotation(fingers,palm);
    }
    private void CrawlArms(PlayerControllerB p, Report lost, Stride cycle)
    {
        var animator = p.playerBodyAnimator;
        if (animator == null || p.inSpecialInteractAnimation) return;
        if (!reach.TryGetValue(animator,out var links)) reach[animator]=links=ArmBones(p,animator);
        var speed = cycle.weight;
        for (int i=0;i<2;i++)
        {
            if(!TraceRules.HasHand(lost,i==0)) continue;
            bool holding=p.isHoldingObject && (lost&Report.LostArms)==0 && TraumaState.Grip(lost)==i;
            var arm = links[i*3]; var fore = links[i*3+1]; var hand = links[i*3+2];
            if (arm == null || fore == null || hand == null || !fore.IsChildOf(arm) || !hand.IsChildOf(fore)) continue;
            float side = i==0 ? -1 : 1;
            var forward = p.transform.forward;
            var outward = p.transform.right*side;
            float phase=cycle.pattern.HandPhase(cycle.phase,i==0);
            float stroke=Mathf.Cos(phase)*speed;
            float lift=Mathf.Max(0,-Mathf.Sin(phase))*speed;
            float upper=Vector3.Distance(fore.position,arm.position);
            float lower=Vector3.Distance(hand.position,fore.position);
            if(upper<.01f || lower<.01f) continue;
            // Reach in front of the shoulder, then pull the body over a bent elbow.
            float length=upper+lower;
            bool solo=cycle.pattern.Arm!=0;
            float lateral=solo?-.035f-.095f*stroke:.055f;
            float reachDistance=cycle.pattern.Style==CrawlStyle.SameSide?.31f:solo?.28f:.235f;
            var target=arm.position+forward*length*(.65f+reachDistance*stroke)+outward*lateral;
            float floor=p.transform.position.y;
            var normal=Vector3.up;
            // On descents shorten the horizontal stroke until the wrist can
            // reach the ground without stretching either arm bone.
            const float downwardReach=1f;
            for(int probe=0;probe<4;probe++)
            {
                var origin=target;
                origin.y=arm.position.y+.45f;
                if(!SolidSurface.Cast(origin,Vector3.down,out var contact,.45f+downwardReach) ||
                    contact.normal.y<=.55f || contact.point.y>p.transform.position.y+.36f) break;
                floor=contact.point.y;
                normal=contact.normal;
                target.y=floor+.077f+.065f*lift;
                if(holding || floor>=p.transform.position.y-.02f ||
                    (target-arm.position).magnitude<=length || probe==3) break;
                target=Vector3.Lerp(arm.position,target,.78f);
            }
            target.y=floor+.077f+.065f*lift;
            if(holding)
            {
                target=arm.position+forward*.39f+outward*.12f;
                target.y=floor+.23f;
            }
            var dir=(target-arm.position).normalized;
            float d=Mathf.Clamp((target-arm.position).magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.001f);
            float along=(upper*upper-lower*lower+d*d)/(2*d);
            var elbow=Vector3.ProjectOnPlane(outward-forward*.18f-Vector3.up*.54f,dir).normalized;
            float bend=Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
            if(!holding && bend>.001f)
            {
                // Pick the point on the elbow circle nearest the sleeve's floor height.
                var up=Vector3.ProjectOnPlane(Vector3.up,dir);
                if(up.sqrMagnitude>.001f)
                {
                    float vertical=Mathf.Clamp((floor+.085f+.04f*lift-arm.position.y-dir.y*along)/(bend*up.magnitude),-1,1);
                    var across=Vector3.Cross(dir,up).normalized;
                    if(Vector3.Dot(across,outward)<0) across=-across;
                    elbow=across*Mathf.Sqrt(1-vertical*vertical)+up.normalized*vertical;
                }
            }
            var armDirection=dir*along+elbow*bend;
            var foreDirection=dir*d-armDirection;
            Save(arm);
            arm.rotation = Quaternion.FromToRotation(fore.position-arm.position,armDirection)*arm.rotation;
            Save(fore);
            fore.rotation = Quaternion.FromToRotation(hand.position-fore.position,foreDirection)*fore.rotation;
            if(!holding)
            {
                // Correct the entire chain when the elbow meets a higher step.
                float support=floor;
                if(SolidSurface.Cast(fore.position+Vector3.up*.42f,Vector3.down,out var step,.42f+downwardReach)
                    && step.normal.y>.55f) support=step.point.y;
                // The IK target can differ from the actual palm when the arm
                // reaches full extension or crosses the edge of a stair.
                var palm=hand.position+forward*.064f;
                if(SolidSurface.Cast(palm+Vector3.up*.39f,Vector3.down,out var pad,.39f+downwardReach)
                    && pad.normal.y>.55f && Mathf.Abs(pad.point.y-floor)<.36f)
                    {floor=pad.point.y;normal=pad.normal;}
                float raise=Mathf.Max(support+.075f-fore.position.y,floor+.078f-hand.position.y);
                if(raise>0) arm.position+=Vector3.up*Mathf.Min(.15f,raise);
                Save(hand);
                if(posesBySkin.TryGetValue(p.thisPlayerModel,out var pose) && pose.Rest(hand,out var rest))
                    hand.localRotation=rest;
                if(!palms.TryGetValue(hand,out var local))
                    palms[hand]=local=PalmFrame(hand,fore,i==0,pose);
                var alongFloor=Vector3.ProjectOnPlane(forward,normal).normalized;
                // Distribute pronation along the forearm without moving the wrist.
                var axis=(hand.position-fore.position).normalized;
                var from=Vector3.ProjectOnPlane(hand.rotation*local*Vector3.up,axis);
                var to=Vector3.ProjectOnPlane(-normal,axis);
                if(from.sqrMagnitude>.001f && to.sqrMagnitude>.001f)
                {
                    float twist=Vector3.SignedAngle(from,to,axis);
                    if(Mathf.Abs(twist)>165) twist=side*Mathf.Abs(twist);
                    fore.rotation=Quaternion.AngleAxis(.65f*twist,axis)*fore.rotation;
                }
                if(alongFloor.sqrMagnitude>.001f)
                    wristTargets.Add((hand,Quaternion.LookRotation(alongFloor,-normal)*Quaternion.Inverse(local)));
            }
        }
    }
    void MaskExternal(PlayerControllerB p,Report lost)
    {
        if(p.IsOwner && !Native.Third) return;
        Mask(p.thisPlayerModel,p.playerBodyAnimator,lost);
        Mask(p.thisPlayerModelLOD1,p.playerBodyAnimator,lost);
        Mask(p.thisPlayerModelLOD2,p.playerBodyAnimator,lost);
    }

    internal void Mask(SkinnedMeshRenderer? mesh, Animator? animator, Report state)
    {
        if (mesh == null || mesh.sharedMesh == null || state == 0 || !seen.Add(mesh)) return;
        if (skins.TryGetValue(mesh,out var existing))
        {
            if (existing.State == state && existing.Matches(mesh.sharedMesh)) return;
            existing.Restore(mesh);
        }
        skins[mesh] = new Skin(mesh,animator,state);
    }

    private void Save(Transform t) => poses.Add((t,t.localPosition,t.localRotation));
    Transform? visor;
    Quaternion visorPose;
    Camera? eye;
    void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext context,Camera camera)
    {
        if(camera==eye && visor!=null) visor.rotation=visorPose;
    }
    internal void Restore()
    {
        if(eye is not null) UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering-=BeforeCamera;
        visor=null;eye=null;
        for (int i=poses.Count-1; i>=0; i--)
        {
            var a=poses[i];
            if (a.t != null) { a.t.localPosition = a.position; a.t.localRotation = a.rotation; }
        }
        poses.Clear();
        RestoreCotSuit();
        foreach(var pair in mirrors) pair.Value.Reset(pair.Key);
        if (hiddenSleeves != null) hiddenSleeves.forceRenderingOff = false;
        hiddenSleeves = null;
    }

    // Keep the live controller intact until KillPlayer. Physical links drive only the render pose.
    private sealed class Collapse
    {
        readonly List<(Transform bone,Rigidbody link)> links=new();
        readonly Quaternion[] targets;
        readonly List<Collider> shapes=new();
        readonly Collider[] ignore;
        internal readonly Report State;
        readonly Transform? deck;
        Vector3 previous;
        public Collapse(PlayerControllerB p,Transform root,Report lost)
        {
            State=lost;
            ignore=p.GetComponentsInChildren<Collider>();
            if(p.isInElevator || p.isInHangarShipRoom) deck=StartOfRound.Instance.elevatorTransform;
            if(deck!=null) previous=deck.position;
            var torso=Link(root,p.transform.position+Vector3.up*1.22f,p.transform.up,.62f,.19f,18f,null);
            if((lost&Report.Head)==0)
            {
                Transform? skull=null;
                foreach(var candidate in root.GetComponentsInChildren<Transform>())
                    if(BoneNames.Match(candidate.name,Limb.Head)) { skull=candidate; break; }
                if(skull!=null) Link(skull,skull.position+Vector3.up*.075f,Vector3.up,.27f,.15f,4f,torso);
            }
            torso.velocity=p.transform.forward*.55f+Vector3.ClampMagnitude(
                p.thisController!=null?p.thisController.velocity:Vector3.zero,4f);
            torso.angularVelocity=p.transform.right*2.7f+p.transform.forward*.65f;
            var animator=p.playerBodyAnimator;
            var arms=animator!=null?ArmBones(p,animator):new Transform?[6];
            var bones=root.GetComponentsInChildren<Transform>();
            for(int i=0;i<4;i++)
            {
                if((lost&TraumaState.Flag((Limb)i))!=0) continue;
                Transform? top=null,mid=null,end=null;
                if(i>=2)
                {
                    int n=(i-2)*3;
                    top=arms[n]; mid=arms[n+1]; end=arms[n+2];
                }
                else if(animator!=null && animator.isHuman)
                {
                    top=animator.GetBoneTransform(Humanoid[i]);
                    mid=animator.GetBoneTransform(i==0?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                    end=animator.GetBoneTransform(i==0?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
                }
                else
                {
                    foreach(var b in bones) if(BoneNames.Match(b.name,(Limb)i)){top=b;break;}
                    if(top!=null) foreach(var b in bones)
                    {
                        if(!b.IsChildOf(top)) continue;
                        string name=b.name.ToLowerInvariant();
                        if(name.Contains("shin") || name.Contains("lower") || name.Contains("calf")) mid=b;
                        if(name.Contains("foot")) end=b;
                    }
                }
                if(top==null || mid==null || !mid.IsChildOf(top)) continue;
                var upper=Segment(top,mid,torso,i<2);
                if(upper!=null && end!=null && end.IsChildOf(mid)) Segment(mid,end,upper,i<2);
            }
            targets=new Quaternion[links.Count];
        }
        Rigidbody? Segment(Transform bone,Transform tip,Rigidbody parent,bool leg)
        {
            var axis=tip.position-bone.position;
            if(axis.magnitude<.075f || axis.magnitude>.85f) return null;
            return Link(bone,(bone.position+tip.position)*.5f,axis.normalized,axis.magnitude,leg?.083f:.062f,leg?4f:2f,parent);
        }
        Rigidbody Link(Transform bone,Vector3 centre,Vector3 axis,float length,float radius,float mass,Rigidbody? parent)
        {
            var go=new GameObject("LT physics "+bone.name);
            var t=go.transform;
            t.SetPositionAndRotation(bone.position,bone.rotation);
            var shape=new GameObject("Contact");
            shape.layer=2; // Ignore Raycast so the casualty never blocks the rescue ray.
            shape.transform.SetParent(t,false);
            shape.transform.SetPositionAndRotation(centre,Quaternion.FromToRotation(Vector3.up,axis));
            var capsule=shape.AddComponent<CapsuleCollider>();
            capsule.radius=radius; capsule.height=Mathf.Max(radius*2,length+radius*.4f);
            var rb=go.AddComponent<Rigidbody>();
            rb.mass=mass; rb.angularDrag=1.6f; rb.solverIterations=12;
            rb.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            foreach(var c in ignore) if(c!=null && c.enabled) Physics.IgnoreCollision(c,capsule);
            foreach(var other in StartOfRound.Instance.allPlayerScripts)
                if(other!=null && other.thisController!=null) Physics.IgnoreCollision(other.thisController,capsule);
            foreach(var c in shapes) Physics.IgnoreCollision(c,capsule);
            if(parent!=null)
            {
                var joint=go.AddComponent<CharacterJoint>();
                joint.connectedBody=parent;
                joint.lowTwistLimit=new SoftJointLimit{limit=-35};
                joint.highTwistLimit=new SoftJointLimit{limit=35};
                joint.swing1Limit=new SoftJointLimit{limit=55};
                joint.swing2Limit=new SoftJointLimit{limit=42};
                joint.enableProjection=true;
            }
            shapes.Add(capsule); links.Add((bone,rb));
            return rb;
        }
        float rise=-1;
        public bool Rising=>rise>=0;
        public bool Stand(Rig rig,PlayerControllerB p,bool local,bool crawling)
        {
            if(rise<0)
            {
                rise=0;
                foreach(var c in shapes) if(c!=null) c.enabled=false;
                foreach(var pair in links) if(pair.link!=null)
                {
                    pair.link.collisionDetectionMode=CollisionDetectionMode.Discrete;
                    pair.link.isKinematic=true;
                }
            }
            rise+=Time.deltaTime;
            float t=Mathf.Clamp01(rise/1.32f);
            if(t>=1) return false;
            float ease=t*t*(3-2*t);
            var shift=deck==null?Vector3.zero:deck.position-previous;
            if(deck!=null) previous=deck.position;
            // Capture the entire target before blending parents. Otherwise their
            // interpolated rotation feeds back into each child's target.
            var root=links[0].bone;
            rig.Save(root);
            if(crawling) rig.CrawlPose(p,root,State,rig.Advance(p,State));
            var destination=root.position;
            for(int i=0;i<links.Count;i++)
                if(links[i].bone!=null) targets[i]=links[i].bone.rotation;
            float bend=crawling?0:Mathf.Sin(Mathf.PI*t);
            for(int i=0;i<links.Count;i++)
            {
                var (bone,link)=links[i];
                if(link==null || bone==null) continue;
                if(shift.sqrMagnitude>0) link.position+=shift;
                if(i!=0) rig.Save(bone);
                else bone.position=Vector3.Lerp(link.position,destination,ease)-Vector3.up*(.15f*bend);
                bone.rotation=Quaternion.AngleAxis(23f*bend,p.transform.right)*Quaternion.Slerp(link.rotation,targets[i],ease);
            }
            if(local && p.gameplayCamera!=null)
            {
                var cam=p.gameplayCamera.transform;
                rig.Save(cam);
                if(crawling) rig.CrawlView(p,cam);
                var end=cam.position;
                cam.position=Vector3.Lerp(p.transform.position+Vector3.up*.31f,end,ease);
                cam.localRotation*=Quaternion.Euler(12*Mathf.Sin(Mathf.PI*t),0,17*(1-ease));
            }
            return true;
        }
        public void Apply(Rig rig)
        {
            var shift=deck==null?Vector3.zero:deck.position-previous;
            if(deck!=null) previous=deck.position;
            var chest=links[0].link;
            if(chest!=null)
            {
                var anchor=links[0].bone.position;
                var drift=chest.position+shift-anchor;
                if(drift.y < -2.15f || drift.sqrMagnitude>9f)
                {
                    shift-=drift;
                    foreach(var part in links)
                        if(part.link!=null) part.link.velocity=Vector3.zero;
                }
            }
            foreach(var (bone,link) in links)
            {
                if(link==null || bone==null) continue;
                if(shift.sqrMagnitude>0) link.position+=shift;
                rig.Save(bone);
                bone.SetPositionAndRotation(link.position,link.rotation);
            }
        }
        public void Dispose()
        {
            foreach(var pair in links) if(pair.link!=null) Object.Destroy(pair.link.gameObject);
        }
    }
    readonly Dictionary<PlayerControllerB,Collapse> falls=new();
    readonly HashSet<PlayerControllerB> activeFalls=new();
    readonly List<PlayerControllerB> expired=new();
    readonly Dictionary<PlayerControllerB,Mesh> samples=new();
    readonly List<Vector3> points=new();
    readonly List<float> heights=new();
    readonly HashSet<PlayerControllerB> measured=new();
    readonly Dictionary<SkinnedMeshRenderer,Transform> leftHands=new();
    void Tend(PlayerControllerB p,bool first,Report report,ulong pose,float progress)
    {
        // Only move render bones. Save restores the animation pose on the next frame.
        if((report&(Report.Treating|Report.Down|Report.Head))!=Report.Treating) return;
        bool self=Medicine.Self(pose);
        var care=Medicine.Gesture(pose);
        bool face=care==Care.Relief || care==Care.Oxygen;
        bool low=care==Care.LeftLeg || care==Care.RightLeg ||
            (self && (int)Medicine.Wound(pose)<6);
        float wave=care==Care.Epinephrine?Mathf.SmoothStep(0,1,Mathf.InverseLerp(.46f,.55f,progress)):Mathf.Sin(Time.time*7f);
        float reachWeight=progress<0?1:Mathf.SmoothStep(0,1,Mathf.Clamp01(progress*5))*
            Mathf.SmoothStep(0,1,Mathf.Clamp01((1-progress)*6));
        if(first)
        {
            var arms=p.thisPlayerModelArms;
            var frame=arms==null?null:arms.transform.parent;
            if(frame==null || frame.name!="ScavengerModelArmsOnly" || p.gameplayCamera==null) return;
            var cam=p.gameplayCamera.transform;
            if(cam.IsChildOf(frame)) return;
            Save(frame);
            float inward=(report&Report.LostRightArm)!=0?1:-1;
            var shift=self?cam.right*(inward*.112f)+cam.up*(face?.155f:low?-.093f:.02f)-cam.forward*(face?.12f:.045f)
                :cam.forward*.105f+cam.up*.036f;
            if(care==Care.Epinephrine) shift+=(self?-cam.forward:cam.forward)*(.105f*wave)-cam.up*.05f;
            frame.position+=(shift+cam.up*(.017f*wave))*reachWeight;
            frame.rotation=Quaternion.AngleAxis((5*wave+(self?inward*12:0))*reachWeight,cam.forward)*frame.rotation;
            return;
        }
        var animator=p.playerBodyAnimator;
        if(animator==null) return;
        if(!reach.TryGetValue(animator,out var chain)) reach[animator]=chain=ArmBones(p,animator);
        for(int i=0;i<2;i++)
        {
            if((report&(i==0?Report.LostLeftArm:Report.LostRightArm))!=0) continue;
            var arm=chain[i*3]; var fore=chain[i*3+1]; var hand=chain[i*3+2];
            if(arm==null || fore==null || hand==null) continue;
            var side=p.transform.right*(i==0?-1:1);
            var grip=arm.position+p.transform.forward*(.36f+.045f*wave)-side*.11f-Vector3.up*.14f;
            if(self)
            {
                float vertical=face?.115f:low?-.49f:-.23f;
                grip=arm.position-side*.17f+p.transform.forward*(face?.24f:.195f)+
                    p.transform.up*(vertical+.023f*wave);
            }
            Reach(arm,fore,hand,Vector3.Lerp(hand.position,grip,reachWeight),side-Vector3.up);
        }
    }

    Transform? wipingHand;
    SkinnedMeshRenderer? wipingRig;
    bool wipeLeft;
    internal void Wipe(PlayerControllerB player,bool left,float phase,Vector3? wound=null)
    {
        bool local=!Native.Third;
        var skin=local?player.thisPlayerModelArms:player.thisPlayerModel;
        if(skin==null || player.gameplayCamera==null) return;
        if(wipingRig!=skin || wipingHand==null || left!=wipeLeft)
        {
            wipingRig=skin;wipeLeft=left;wipingHand=null;
            foreach(var bone in skin.bones)
            {
                if(bone==null) continue;
                string name=bone.name.ToLowerInvariant().Replace("mixamorig:","").Replace("_","").Replace(".","");
                if(name==(left?"handl":"handr") || name==(left?"lefthand":"righthand"))
                {wipingHand=bone;break;}
            }
        }
        var hand=wipingHand;
        if(hand==null || hand.parent==null || hand.parent.parent==null) return;
        var frame=player.gameplayCamera.transform;
        var side=frame.right*(left?-1:1);
        var target=wound??frame.position+frame.forward*.24f+side*(.21f-.42f*phase)-frame.up*.065f;
        Reach(hand.parent.parent,hand.parent,hand,Vector3.Lerp(hand.position,target,
            wound.HasValue?phase:Mathf.Clamp01(5*Mathf.Min(phase,1-phase))),side-frame.up);
    }

    readonly Dictionary<SkinnedMeshRenderer,Transform[]> wrists=new();
    readonly List<MeshRenderer> props=new();
    void Tremor(PlayerControllerB p,bool first,StressStage stage,Report loss,int toxicity)
    {
        if((toxicity<2 && stage<StressStage.Terrified) || (loss&Report.Down)!=0) return;
        var skin=first?p.thisPlayerModelArms:p.thisPlayerModel;
        if(skin==null) return;
        if(!wrists.TryGetValue(skin,out var pair))
        {
            wrists[skin]=pair=new Transform[2];
            foreach(var b in skin.bones)
            {
                if(b==null || (p.gameplayCamera!=null && p.gameplayCamera.transform.IsChildOf(b))) continue;
                if(b.name=="hand.L" || b.name=="LeftHand" || b.name=="mixamorig:LeftHand") pair[0]=b;
                if(b.name=="hand.R" || b.name=="RightHand" || b.name=="mixamorig:RightHand") pair[1]=b;
            }
        }
        float t=Time.time+p.actualClientId%13;
        float gain=toxicity==3?5f:toxicity==2?3.5f:stage==StressStage.Panic?1.8f:.85f;
        for(int i=0;i<2;i++)
        {
            var hand=pair[i];
            if(hand==null || !TraceRules.HasHand(loss,i==0)) continue;
            Save(hand);
            hand.localRotation*=Quaternion.Euler(gain*Mathf.Sin(53*t+i),0,gain*Mathf.Sin(73*t+i));
        }
        // Only visual leaf nodes. Never move the item root, its socket, lights or colliders.
        if(!p.isHoldingObject) return;
        var item=Cases.Held(p);
        if(item==null || item.isPocketed) return;
        item.GetComponentsInChildren<MeshRenderer>(false,props);
        foreach(var mesh in props)
        {
            var node=mesh.transform;
            if(node==item.transform || node.childCount!=0 || node.GetComponent<Collider>()!=null ||
                node.GetComponent<Light>()!=null || node.GetComponent<Camera>()!=null) continue;
            Save(node);
            node.position+=p.transform.right*(.001f*gain*Mathf.Sin(53*t+1));
        }
        props.Clear();
    }

    void HeldPose(PlayerControllerB p,bool local,Report lost)
    {
        var item=Cases.Held(p);
        if(item==null || item.isPocketed || !item.isHeld || item.itemProperties==null) return;
        int side=TraumaState.Grip(lost);
        bool crawling=(lost&(Report.LostLegs|Report.Prone))!=0;
        bool first=local && !Native.Third && !crawling;
        if(side<0 || (side==1 && !crawling && !(local && Native.Third))) return;
        var socket=first?p.localItemHolder:p.serverItemHolder;
        var anchor=item.parentObject;
        if(socket==null || anchor==null || (anchor!=p.localItemHolder && anchor!=p.serverItemHolder)) return;
        var pos=socket.position;
        var rot=socket.rotation;
        var delta=item.itemProperties.positionOffset;
        if(side==0)
        {
            var skin=first?p.thisPlayerModelArms:p.thisPlayerModel;
            if(skin==null) return;
            if(!leftHands.TryGetValue(skin,out var hand) || hand==null)
            {
                foreach(var b in skin.bones)
                    if(b!=null && (b.name=="hand.L" || b.name=="LeftHand" || b.name=="mixamorig:LeftHand"))
                    {leftHands[skin]=hand=b;break;}
            }
            if(hand==null) return;
            // Preserve vanilla item orientation and offset. Mirror only the grip position.
            var frame=first && p.gameplayCamera!=null?p.gameplayCamera.transform:p.transform;
            var original=socket.position+socket.rotation*delta;
            if(first)
            {
                var point=frame.InverseTransformPoint(original);
                point.x=-Mathf.Clamp(Mathf.Abs(point.x),.16f,.34f);
                point.y=Mathf.Clamp(point.y,-.26f,-.11f);
                point.z=Mathf.Clamp(point.z,.46f,.86f);
                var target=frame.TransformPoint(point);
                pos=target-rot*delta;
                var fore=hand.parent;
                if(fore!=null && fore.parent!=null && fore.name.Contains("lower") && fore.parent.name.Contains("upper"))
                    Reach(fore.parent,fore,hand,pos,-frame.right-frame.up);
            }
            else
            {
                var fore=hand.parent;
                if(fore!=null && fore.parent!=null && fore.name.Contains("lower") && fore.parent.name.Contains("upper"))
                {
                    var target=fore.parent.position+frame.forward*.42f-frame.right*.07f-Vector3.up*(crawling?.02f:.27f);
                    Reach(fore.parent,fore,hand,target,-frame.right-Vector3.up);
                }
                pos=hand.position+frame.forward*.105f+Vector3.up*.035f;
            }
        }
        // Keep vanilla's LateUpdate from overriding the corrected grip.
        // Save/Restore leaves the source sockets unchanged for the next update.
        if(side==0 || anchor!=socket)
        {
            Save(anchor);
            anchor.SetPositionAndRotation(pos+rot*(delta-item.itemProperties.positionOffset),rot);
        }
        item.transform.SetPositionAndRotation(pos+rot*delta,rot*Quaternion.Euler(item.itemProperties.rotationOffset));
    }

    void CrawlView(PlayerControllerB p,Transform camera)
    {
        var start=camera.position;
        var destination=p.transform.position+Vector3.up*.39f;
        if(p.IsOwner && !Native.Third)
        {
            destination+=Vector3.up*.055f;
            float pitch=Mathf.Asin(Mathf.Clamp(-camera.forward.y,-1,1))*Mathf.Rad2Deg;
            float correction=MotionRules.CrawlPitch(pitch)-pitch;
            if(Mathf.Abs(correction)>.001f)
            {
                var right=Vector3.Cross(Vector3.up,camera.forward);
                if(right.sqrMagnitude<.0001f) right=p.transform.right;
                camera.rotation=Quaternion.AngleAxis(correction,right.normalized)*camera.rotation;
            }
        }
        var delta=destination-start;
        camera.position=destination;
        // The v81 arms and camera are sibling rigs. Translate both by the
        // same world delta, irrespective of the view pitch.
        var sleeves=p.thisPlayerModelArms;
        var frame=sleeves==null?null:sleeves.transform.parent;
        if(frame!=null && frame.name=="ScavengerModelArmsOnly" && !frame.IsChildOf(camera)
            && !camera.IsChildOf(frame))
        {
            Save(frame);
            frame.position+=delta;
        }
        var glass=p.localVisor;
        if(glass!=null && !glass.IsChildOf(camera) && !camera.IsChildOf(glass)
            && !Native.Third && p.localVisorTargetPoint!=null)
        {
            Save(glass);
            // Translate the helmet with the eyes without cancelling its
            // existing lag and angular motion relative to the camera.
            glass.position+=delta;
        }
    }

    void Prone(PlayerControllerB p,Transform root,float sway,float bob,float roll)
    {
        var chest=root.Find("spine.001/spine.002/spine.003");
        var neck=chest==null?null:chest.Find("spine.004");
        var forward=p.transform.forward;
        var normal=Vector3.up;
        if(Physics.Raycast(p.transform.position+Vector3.up*.4f,Vector3.down,out var hit,1.1f,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore) && hit.normal.y>.65f)
            normal=hit.normal;
        forward=Vector3.ProjectOnPlane(forward,normal).normalized;
        var axis=chest==null?Vector3.up:(chest.position-root.position).normalized;
        var turn=Quaternion.FromToRotation(axis,(forward+normal*(.025f+bob)).normalized);
        root.SetPositionAndRotation(p.transform.position-forward*.24f+normal*.20f+p.transform.right*(sway*.024f-roll*.0025f),
            Quaternion.AngleAxis(sway*5f+roll,forward)*turn*root.rotation);
        if(neck!=null)
        {
            Save(neck);
            neck.rotation=Quaternion.AngleAxis(-63f,p.transform.right)*neck.rotation;
        }
    }

    // All adjustments go through Save and are undone before the next animation frame.
    sealed class Motion
    {
        internal Vector3 last,velocity,lean;
        internal float roll,phase,blend,yaw,lastYaw;
        internal int frame=-1;
        internal readonly float[] offsets=new float[2];
        internal readonly Vector3[] normals={Vector3.up,Vector3.up};
        internal readonly Transform?[] legs=new Transform?[6];
        internal Transform? root;
    }
    readonly Dictionary<PlayerControllerB,Motion> motion=new();
    void BlendPose(int start,float amount)
    {
        if(amount>=1) return;
        for(int i=poses.Count-1;i>=start;i--)
        {
            var a=poses[i];
            a.t.localPosition=Vector3.Lerp(a.position,a.t.localPosition,amount);
            a.t.localRotation=Quaternion.Slerp(a.rotation,a.t.localRotation,amount);
        }
    }

    float Locomotion(PlayerControllerB p,bool local,Report state,bool low,byte fittings)
    {
        if(!motion.TryGetValue(p,out var m)) motion[p]=m=new Motion();
        var root=p.thisPlayerModel.rootBone;
        var dt=Mathf.Max(.001f,Time.deltaTime);
        var delta=p.transform.localPosition-m.last;
        bool reset=m.frame!=Time.frameCount-1 || delta.sqrMagnitude>1 || m.root!=root;
        var view=p.gameplayCamera==null?null:p.gameplayCamera.transform;
        float heading=local && view!=null?view.eulerAngles.y:p.transform.eulerAngles.y;
        if(reset)
        {
            m.velocity=m.lean=Vector3.zero;
            m.roll=m.yaw=m.phase=0;
            m.lastYaw=heading;
            m.blend=low?1:0;
            for(int i=0;i<2;i++)
            {
                m.offsets[i]=0; m.normals[i]=Vector3.up;
                string suffix=i==0?".L":".R";
                var thigh=m.legs[3*i]=root.Find("thigh"+suffix);
                var shin=m.legs[3*i+1]=thigh==null?null:thigh.Find("shin"+suffix);
                m.legs[3*i+2]=shin==null?null:shin.Find("foot"+suffix);
                if(m.legs[3*i+2]==null && p.playerBodyAnimator!=null && p.playerBodyAnimator.isHuman)
                {
                    var animator=p.playerBodyAnimator;
                    m.legs[3*i]=animator.GetBoneTransform(i==0?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg);
                    m.legs[3*i+1]=animator.GetBoneTransform(i==0?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                    m.legs[3*i+2]=animator.GetBoneTransform(i==0?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
                }
            }
            m.root=root;
        }
        m.frame=Time.frameCount;
        m.last=p.transform.localPosition;
        m.blend=Mathf.MoveTowards(m.blend,low?1:0,dt*2.7f);
        if(m.blend>0) return Mathf.SmoothStep(0,1,m.blend);
        if(p.inVehicleAnimation || p.inSpecialInteractAnimation || p.isClimbingLadder ||
           p.thisController==null || (local && !p.thisController.isGrounded)) return 0;
        var world=p.transform.parent==null?delta:p.transform.parent.TransformDirection(delta);
        var v=reset?Vector3.zero:Vector3.ClampMagnitude(p.transform.InverseTransformDirection(world)/dt,9);
        v.y=0;
        m.lean=Vector3.Lerp(m.lean,Vector3.ClampMagnitude(v-m.velocity,3),1-Mathf.Exp(-9*dt));
        m.velocity=Vector3.Lerp(m.velocity,v,1-Mathf.Exp(-6*dt));
        m.yaw=MotionRules.Approach(m.yaw,Mathf.Clamp(Mathf.DeltaAngle(m.lastYaw,heading)/dt,-240,240),12,dt);
        m.lastYaw=heading;
        m.phase=(m.phase+v.magnitude*dt*4.8f)%(2*Mathf.PI);
        float limp=MotionRules.Limp(state,fittings);
        float step=Mathf.Clamp01(v.magnitude)*Mathf.Sin(m.phase);
        float dip=Mathf.Max(0,step*limp);
        m.roll=MotionRules.Approach(m.roll,-limp*(2.5f+4*dip)-1.4f*m.lean.x,12,dt);
        Save(root);
        root.position+=p.transform.right*(limp*.037f)-Vector3.up*(dip*.046f);
        root.rotation=p.transform.rotation*Quaternion.Euler(m.lean.z*1.7f,-m.yaw*.015f,m.roll)
            *Quaternion.Inverse(p.transform.rotation)*root.rotation;
        int mask=StartOfRound.Instance.collidersAndRoomMaskAndDefault;
        for(int i=0;i<2;i++)
        {
            var thigh=m.legs[3*i]; var shin=m.legs[3*i+1]; var foot=m.legs[3*i+2];
            if(thigh==null || shin==null || foot==null) continue;
            float y=p.transform.position.y;
            float amount=MotionRules.Plant(foot.position.y-y-.095f);
            float offset=0;
            var normal=Vector3.up;
            if(Physics.Raycast(foot.position+Vector3.up*.29f,Vector3.down,out var hit,.72f,mask,QueryTriggerInteraction.Ignore)
               && hit.normal.y>.65f)
            {
                offset=Mathf.Clamp(hit.point.y+.095f-foot.position.y,-.13f,.19f)*amount;
                normal=Vector3.Slerp(Vector3.up,hit.normal,amount);
            }
            m.offsets[i]=MotionRules.Approach(m.offsets[i],offset,22,dt);
            m.normals[i]=Vector3.Slerp(m.normals[i],normal,1-Mathf.Exp(-20*dt));
            var rotation=foot.rotation;
            float shorten=(i==0?limp:-limp)>0?dip*.09f:0;
            if(Mathf.Abs(m.offsets[i])<.001f && shorten<.001f && m.normals[i].y>.9999f) continue;
            Reach(thigh,shin,foot,foot.position+Vector3.up*m.offsets[i]-p.transform.forward*shorten,p.transform.forward);
            Save(foot);
            foot.rotation=Quaternion.FromToRotation(Vector3.up,m.normals[i])*rotation;
        }
        if(local && !Native.Third && view!=null)
        {
            Save(view);
            view.localRotation*=Quaternion.Euler(m.lean.z*.36f,-m.yaw*.002f,m.roll*.32f);
            view.position-=Vector3.up*dip*.024f;
            var glass=p.localVisor;
            if(glass!=null && !view.IsChildOf(glass))
            {
                Save(glass);
                glass.localRotation*=Quaternion.Euler(m.lean.z*.29f,-m.yaw*.005f,-m.roll*.14f);
            }
            var frame=p.thisPlayerModelArms==null?null:p.thisPlayerModelArms.transform.parent;
            if(frame!=null && frame.name=="ScavengerModelArmsOnly" && !view.IsChildOf(frame))
            {
                Save(frame);
                frame.position-=view.right*(m.yaw*.00016f+m.lean.x*.011f)+view.forward*m.lean.z*.012f;
                frame.rotation=Quaternion.AngleAxis(-m.yaw*.018f,view.up)*frame.rotation;
            }
        }
        // The game raises both sleeves near walls. Don't override one wrist.
        return 0;
    }

    // LateUpdate overlay only. Restore() removes these overrides before animation.
    readonly Dictionary<Transform,Quaternion> fixedLimbs=new();
    void LockMissing(PlayerControllerB p,Transform root,Report lost)
    {
        posesBySkin.TryGetValue(p.thisPlayerModel,out var pose);
        if((lost&Report.LostArms)!=0 && p.playerBodyAnimator!=null)
        {
            var animator=p.playerBodyAnimator;
            if(!reach.TryGetValue(animator,out var chain)) reach[animator]=chain=ArmBones(p,animator);
            for(int i=0;i<2;i++)
            {
                if(TraceRules.HasHand(lost,i==0)) continue;
                var shoulder=chain[3*i]?.parent;
                if(shoulder!=null && shoulder.name.ToLowerInvariant().Contains("shoulder")) Lock(shoulder);
                for(int j=0;j<3;j++) Lock(chain[3*i+j]);
            }
        }
        for(int i=0;i<2;i++)
        {
            if((lost&(i==0?Report.LostLeftLeg:Report.LostRightLeg))==0) continue;
            bool left=i==0;
            var thigh=root.Find(left?"thigh.L":"thigh.R");
            var shin=thigh==null?null:thigh.Find(left?"shin.L":"shin.R");
            var foot=shin==null?null:shin.Find(left?"foot.L":"foot.R");
            var a=p.playerBodyAnimator;
            if(foot==null && a!=null && a.isHuman)
            {
                thigh=a.GetBoneTransform(left?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg);
                shin=a.GetBoneTransform(left?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg);
                foot=a.GetBoneTransform(left?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot);
            }
            Lock(thigh);Lock(shin);Lock(foot);
        }
        void Lock(Transform? bone)
        {
            if(bone==null) return;
            if(!fixedLimbs.TryGetValue(bone,out var rest))
            {
                if(pose==null || !pose.Rest(bone,out rest)) rest=bone.localRotation;
                fixedLimbs[bone]=rest;
            }
            Save(bone);bone.localRotation=rest;
        }
    }

    void CrawlPose(PlayerControllerB p,Transform root,Report lost,Stride cycle)
    {
        var gait=cycle.pattern;
        float wave=Mathf.Sin(cycle.phase)*cycle.weight;
        float gather=Mathf.Cos(cycle.phase)*cycle.weight;
        float push=Mathf.Max(0,wave);
        // Positive rotation around forward lowers the left hip.
        float roll=-TraumaState.Roll(lost),yaw=0,arch=0,slide=0,sway=wave;
        switch(gait.Style)
        {
            case CrawlStyle.Tripod:
                roll+=gait.Leg*10*push;sway=-gait.Leg*wave;
                break;
            case CrawlStyle.Paired:
                sway=0;slide=.045f*gather;arch=6*gather;
                break;
            case CrawlStyle.Single:
                yaw=-gait.Arm*15*gather;roll=gait.Arm*(9+10*push);
                sway=-gait.Arm*wave;slide=.036f*gather;
                break;
            case CrawlStyle.SameSide:
                roll=-gait.Leg*(9+12*push);yaw=-gait.Arm*12*gather;
                sway=gait.Arm*wave;slide=.042f*gather;
                break;
            case CrawlStyle.Diagonal:
                yaw=-gait.Arm*21*gather;roll+=gait.Leg*8*push;sway=gait.Arm*wave;
                break;
            case CrawlStyle.LegPush:
                sway=-gait.Leg*wave;arch=15*(gather+cycle.weight)*.5f;
                roll+=gait.Leg*8*push;slide=.045f*gather;
                break;
            case CrawlStyle.Spine:
                arch=17*gather;roll=12*wave;slide=.063f*gather;
                break;
        }
        Prone(p,root,sway,Mathf.Sin(cycle.phase*2)*.018f*cycle.weight,roll);
        root.position+=p.transform.forward*slide;
        var waist=root.Find("spine.001");
        var chest=waist==null?null:waist.Find("spine.002");
        if(waist!=null && (yaw!=0 || arch!=0))
        {
            Save(waist);
            waist.rotation=Quaternion.AngleAxis(yaw,p.transform.up)*
                Quaternion.AngleAxis(-arch,p.transform.right)*waist.rotation;
            if(chest!=null)
            {
                Save(chest);
                float bend=gait.Style==CrawlStyle.Spine?arch*1.6f-8*wave:arch*.35f;
                chest.rotation=Quaternion.AngleAxis(bend,p.transform.right)*chest.rotation;
            }
        }
        LockMissing(p,root,lost);
        Ground(p,root);
        TrailLeg(p,root,lost,cycle);
        CrawlArms(p,lost,cycle);
    }

    internal void Reach(Transform upper,Transform joint,Transform end,Vector3 target,Vector3 pole)
    {
        float a=Vector3.Distance(upper.position,joint.position), b=Vector3.Distance(joint.position,end.position);
        if(a<.01f || b<.01f) return;
        var line=target-upper.position;
        var dir=line.normalized;
        float d=Mathf.Clamp(line.magnitude,Mathf.Abs(a-b)+.001f,a+b-.001f);
        float along=(a*a-b*b+d*d)/(2*d);
        var bend=Vector3.ProjectOnPlane(pole,dir).normalized;
        var first=dir*along+bend*Mathf.Sqrt(Mathf.Max(0,a*a-along*along));
        Save(upper);
        Save(joint);
        upper.rotation=Quaternion.FromToRotation(joint.position-upper.position,first)*upper.rotation;
        joint.rotation=Quaternion.FromToRotation(end.position-joint.position,dir*d-first)*joint.rotation;
    }

    void TrailLeg(PlayerControllerB p,Transform root,Report lost,Stride cycle)
    {
        if((lost&Report.LostLegs)==Report.LostLegs) return;
        if((lost&Report.LostLegs)==0)
        {
            TrailLeg(p,root,Report.LostRightLeg,cycle);
            TrailLeg(p,root,Report.LostLeftLeg,cycle);
            return;
        }
        bool left=(lost&Report.LostLeftLeg)==0;
        var thigh=root.Find(left?"thigh.L":"thigh.R");
        var knee=thigh==null?null:thigh.Find(left?"shin.L":"shin.R");
        var foot=knee==null?null:knee.Find(left?"foot.L":"foot.R");
        if(thigh==null || knee==null || foot==null) return;
        var back=-p.transform.forward;
        var lateral=p.transform.right*(left?-1:1);
        if(posesBySkin.TryGetValue(p.thisPlayerModel,out var pose))
        {
            void ResetPart(Transform part) {
                if(pose.Rest(part,out var rotation)) {Save(part);part.localRotation=rotation;} }
            ResetPart(thigh); ResetPart(knee); ResetPart(foot);
        }
        var gait=cycle.pattern;
        float phase=cycle.phase+(gait.Style==CrawlStyle.Prone && !left?Mathf.PI:0);
        float draw=(1+Mathf.Cos(phase))*.5f*cycle.weight;
        float lift=Mathf.Max(0,-Mathf.Sin(phase))*cycle.weight;
        float flex=gait.Style switch
        {
            CrawlStyle.LegPush=>.43f,CrawlStyle.SameSide=>.36f,
            CrawlStyle.Diagonal=>.31f,CrawlStyle.Tripod=>.26f,_=>.10f
        };
        float length=Vector3.Distance(thigh.position,knee.position)+Vector3.Distance(knee.position,foot.position);
        var target=thigh.position+back*(length*(.963f-flex*draw))+lateral*(.095f+.13f*draw);
        float floor=p.transform.position.y;
        if(Physics.Raycast(target+Vector3.up*.45f,Vector3.down,out var hit,1.25f,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore)
            && hit.normal.y>.55f) floor=hit.point.y;
        target.y=floor+.10f+.058f*lift;
        Reach(thigh,knee,foot,target,lateral+Vector3.up*.035f);
        float correction=target.y-foot.position.y;
        if(SolidSurface.Cast(knee.position+Vector3.up*.45f,Vector3.down,out var support,1.05f)
            && support.normal.y>.55f)
            correction=Mathf.Max(correction,support.point.y+.093f-knee.position.y);
        if(correction>0)
        {
            Save(thigh);
            thigh.position+=Vector3.up*Mathf.Min(correction,.12f);
        }
    }

    // Cache the subset and bind data once per actual suit. No mesh upload,
    // normal/tangent baking or index buffer changes for the ground probe.
    sealed class Support
    {
        internal readonly Mesh source;
        readonly Transform[] bones;
        readonly Matrix4x4[] bind,pose;
        readonly BoneWeight[] weights;
        readonly Vector3[] rest;
        readonly List<int> indices=new();
        internal float nextProbe,relative;
        internal Vector3 lastRoot,lastNormal;
        internal Quaternion lastRotation;
        internal bool[]? lastTorso;
        internal Support(SkinnedMeshRenderer skin)
        {
            source=skin.sharedMesh;
            bones=skin.bones;
            pose=new Matrix4x4[bones.Length];
            bind=source.isReadable?source.bindposes:System.Array.Empty<Matrix4x4>();
            weights=source.isReadable?source.boneWeights:System.Array.Empty<BoneWeight>();
            rest=source.isReadable?source.vertices:System.Array.Empty<Vector3>();
            var spine=System.Array.ConvertAll(bones,b=>b!=null && MotionRules.Torso(b.name.ToLowerInvariant()));
            for(int i=0;i<weights.Length;i++)
            {
                int k=weights[i].boneIndex0;
                if((uint)k<(uint)spine.Length && spine[k]) indices.Add(i);
            }
            if(indices.Count<12) indices.Clear();
        }
        internal bool Sample(Matrix4x4 inverse, List<Vector3> output,bool[]? torso)
        {
            if(indices.Count==0 || bind.Length!=bones.Length || weights.Length!=rest.Length) return false;
            for(int j=0;j<bones.Length;j++)
            {
                if(bones[j]==null) return false;
                pose[j]=inverse*bones[j].localToWorldMatrix*bind[j];
            }
            output.Clear();
            foreach(int i in indices)
            {
                if(torso!=null && i<torso.Length && !torso[i]) continue;
                var w=weights[i];var v=rest[i];
                var point=pose[w.boneIndex0].MultiplyPoint3x4(v)*w.weight0;
                if(w.weight1>0) point+=pose[w.boneIndex1].MultiplyPoint3x4(v)*w.weight1;
                if(w.weight2>0) point+=pose[w.boneIndex2].MultiplyPoint3x4(v)*w.weight2;
                if(w.weight3>0) point+=pose[w.boneIndex3].MultiplyPoint3x4(v)*w.weight3;
                output.Add(point);
            }
            return true;
        }
    }
    readonly Dictionary<SkinnedMeshRenderer,Support> supportMasks=new();
    Support SupportFor(SkinnedMeshRenderer skin)
    {
        if(!supportMasks.TryGetValue(skin,out var sample) || sample.source!=skin.sharedMesh)
            supportMasks[skin]=sample=new Support(skin);
        return sample;
    }

    void Ground(PlayerControllerB p, Transform root)
    {
        var skin=p.thisPlayerModel;
        if(skin==null || skin.sharedMesh==null) return;
        var basis=p.transform;
        var inverse=basis.worldToLocalMatrix;
        skins.TryGetValue(skin,out var cut);
        var sample=SupportFor(skin);
        var centre=basis.position;
        float floor=centre.y;
        var normal=Vector3.up;
        if(Physics.Raycast(centre+Vector3.up*.36f,Vector3.down,out var hit,1.25f,
            StartOfRound.Instance.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore) && hit.normal.y>.65f)
            {floor=hit.point.y;normal=hit.normal;}
        var pivot=inverse.MultiplyPoint3x4(root.position);
        var orientation=Quaternion.Inverse(basis.rotation)*root.rotation;
        var localNormal=basis.InverseTransformDirection(normal);
        if(Time.time<sample.nextProbe && sample.lastTorso==cut?.Torso &&
           (sample.lastRoot-pivot).sqrMagnitude<.000025f && (localNormal-sample.lastNormal).sqrMagnitude<.00001f &&
           Mathf.Abs(Quaternion.Dot(orientation,sample.lastRotation))>.99999f)
        {
            root.position+=Vector3.up*TraumaState.Support(floor,centre.y+pivot.y+sample.relative);
            return;
        }
        var direct=sample.Sample(inverse,points,cut?.Torso);
        var matrix=Matrix4x4.identity;
        if(!direct)
        {
            if(!samples.TryGetValue(p,out var mesh)) samples[p]=mesh=new Mesh();
            Rig.Bake(skin,mesh);
            mesh.GetVertices(points);
            matrix=inverse*skin.transform.localToWorldMatrix;
        }
        heights.Clear();
        var vertical=basis.localToWorldMatrix.transpose.MultiplyVector(normal)/normal.y;
        for(int i=0;i<points.Count;i++)
        {
            if(!direct && cut!=null && i<cut.Torso.Length && !cut.Torso[i]) continue;
            var local=direct?points[i]:matrix.MultiplyPoint3x4(points[i]);
            if(Mathf.Abs(local.x)<.26f && local.z>-.46f && local.z<.56f)
            {
                heights.Add(Vector3.Dot(local,vertical));
            }
        }
        float low=centre.y+.17f;
        if(heights.Count>10)
        {
            low=centre.y+MotionRules.SupportHeight(heights);
        }
        sample.lastRoot=pivot;sample.lastRotation=orientation;sample.lastNormal=localNormal;
        sample.lastTorso=cut?.Torso;sample.nextProbe=Time.time+.066f;
        sample.relative=low-centre.y-pivot.y;
        float offset=TraumaState.Support(floor,low);
        root.position+=Vector3.up*offset;
        if(measured.Add(p))
            Debug.Log($"[LT ground] samples={heights.Count} floor={floor:F3} torso={low:F3} correction={offset:F3} root={root.name}");
    }
    readonly Dictionary<SkinnedMeshRenderer,Mesh> originalSuits=new();
    static readonly Dictionary<Mesh,bool[]> packs=new();
    internal static bool[]? PackVertices(Mesh mesh)=>packs.TryGetValue(mesh,out var mask)?mask:null;

    void FitPack(SkinnedMeshRenderer? skin)
    {
        if(skin==null || originalSuits.ContainsKey(skin)) return;
        var source=skin.sharedMesh;
        if(source==null || !source.isReadable || source.vertexCount!=7998) return;
        originalSuits.Add(skin,source);
        int spine=System.Array.FindIndex(skin.bones,b=>b!=null && b.name=="spine.003");
        if(spine<0) return;

        // Weld UV seams for connectivity only. Guard the three measured
        // ScavengerModel islands so a replacement suit keeps its own weights.
        var points=source.vertices;
        var parent=new int[points.Length];
        var weld=new Dictionary<Vector3,int>();
        int Root(int n)
        {
            while(parent[n]!=n) n=parent[n]=parent[parent[n]];
            return n;
        }
        for(int i=0;i<points.Length;i++)
        {
            if(!weld.TryGetValue(points[i],out parent[i])) weld[points[i]]=parent[i]=i;
        }
        var indices=source.triangles;
        for(int i=0;i<indices.Length;i+=3)
        {
            int a=Root(indices[i]);
            parent[Root(indices[i+1])]=a;
            parent[Root(indices[i+2])]=a;
        }
        int tank=Root(503),right=Root(506),left=Root(518);
        var counts=new int[parent.Length];
        for(int i=0;i<parent.Length;i++) counts[Root(i)]++;
        if(counts[tank]!=675 || counts[right]!=262 || counts[left]!=203) return;
        var mask=new bool[parent.Length];
        var weights=source.boneWeights;
        if(weights.Length!=mask.Length) return;
        for(int i=0;i<mask.Length;i++)
        {
            int part=Root(i);
            if(part!=tank && part!=right && part!=left) continue;
            mask[i]=true;
            weights[i]=new BoneWeight{boneIndex0=spine,weight0=1};
        }
        var fixedSuit=Object.Instantiate(source);
        fixedSuit.boneWeights=weights;
        packs.Add(fixedSuit,mask);
        skin.sharedMesh=fixedSuit;
    }

    void InspectFittings(PlayerControllerB player,byte fittings)
    {
        if(player.isHoldingObject || player.isClimbingLadder || player.inSpecialInteractAnimation ||
            player.gameplayCamera==null || player.playerBodyAnimator==null || player.thisPlayerModel==null) return;
        var view=player.gameplayCamera.transform;
        float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.58f,.95f,-view.forward.y));
        if(weight<=0) return;
        var animator=player.playerBodyAnimator;
        if(!reach.TryGetValue(animator,out var chain)) reach[animator]=chain=ArmBones(player,animator);
        for(int i=0;i<2;i++)
        {
            if(TraumaState.Socket(fittings,i+2) is not (1 or 2)) continue;
            var arm=chain[3*i]; var elbow=chain[3*i+1]; var hand=chain[3*i+2];
            if(arm==null || elbow==null || hand==null || view.IsChildOf(arm)) continue;
            var forward=player.transform.forward;
            var side=player.transform.right*(i==0?-1:1);
            void Aim(Transform joint,Transform end,Vector3 direction)
            {
                Save(joint);
                var turn=Quaternion.FromToRotation(end.position-joint.position,direction);
                joint.rotation=Quaternion.Slerp(Quaternion.identity,turn,weight)*joint.rotation;
            }
            Aim(arm,elbow,Vector3.down+forward*.42f+side*.24f);
            Aim(elbow,hand,Vector3.down*.5f+forward-side*.28f);
        }
    }

    static bool Healthy(PlayerControllerB? owner,TraumaState body,StartOfRound round)
    {
        bool solo=owner!=null && round.connectedPlayersAmount==0 && owner.isPlayerControlled && !owner.isPlayerDead;
        return solo && !body.Injured && !body.Occupied && !body.Carried && !body.Prone &&
            !body.Terminal && !body.Life.Down && body.Prosthetics==0 && body.Treatment==Care.None &&
            body.Life.Pulse>=60 && body.Life.Pulse<=85 && body.Life.Air>=.95f &&
            body.Life.Stage==0 && body.Life.Toxicity==0 && !owner!.isHoldingObject;
    }
    internal bool Resting(PlayerControllerB? owner,TraumaState body,FieldSession link)
    {
        var round=StartOfRound.Instance;
        if(round==null || round.shipIsLeaving || body.Life.Holding || body.Life.Inhaling) return false;
        bool healthy=Healthy(owner,body,round);
        if(healthy && skins.Count==0 && mirrors.Count==0 && falls.Count==0 && owner!=null &&
           owner.health==100 && !owner.isCrouching && !owner.isClimbingLadder && !owner.isSprinting &&
           !body.Immobile && !body.Crawling && !Native.Third && !link.Passenger(owner.actualClientId,out _) &&
           owner.thisPlayerModel!=null && owner.thisPlayerModel.rootBone!=null &&
           motion.TryGetValue(owner,out var still) && still.root==owner.thisPlayerModel.rootBone &&
           still.frame==Time.frameCount-1 && still.blend==0 && (Time.frameCount&7)!=0 &&
           (owner.transform.localPosition-still.last).sqrMagnitude<1e-10f &&
           still.velocity.sqrMagnitude<1e-6f && still.lean.sqrMagnitude<1e-6f &&
           Mathf.Abs(still.roll)<.001f && Mathf.Abs(still.yaw)<2 && owner.gameplayCamera!=null &&
           Mathf.Abs(Mathf.DeltaAngle(still.lastYaw,owner.gameplayCamera.transform.eulerAngles.y))<.2f &&
           body.Life.Gasp==0 && body.Life.Panic==0 && body.Life.HeadTilt==0 && body.Life.ShockFade==0)
        {
            // A stationary animated body still needs its feet planted on slopes.
            // Avoid the full trauma traversal without losing those corrections.
            if(Mathf.Abs(still.offsets[0])>=.001f || Mathf.Abs(still.offsets[1])>=.001f ||
                still.normals[0].y<=.9999f || still.normals[1].y<=.9999f || Mathf.Abs(still.yaw)>=.01f)
                Locomotion(owner,true,body.State(),false,0);
            else still.frame=Time.frameCount;
            MaskMimics();
            return true;
        }
        return false;
    }

    internal void Apply(PlayerControllerB? owner, TraumaState body, FieldSession link)
    {
        var round = StartOfRound.Instance;
        if (round == null || round.allPlayerScripts == null) return;
        bool healthy=Healthy(owner,body,round);
        wristTargets.Clear();
        prostheses.Begin();
        Sleeves(owner,body.State()|TraumaState.Covered(body.Prosthetics));
        spiral.Update(link);
        activeFalls.Clear();
        seen.Clear();
        foreach (var p in round.allPlayerScripts)
        {
            if (p == null) continue;
            if(!p.isPlayerControlled && !p.isPlayerDead) continue;
            if(p.isPlayerControlled)
            {
                FitPack(p.thisPlayerModel);
                if(p.thisPlayerModel!=null && p.thisPlayerModel.sharedMesh!=null) SupportFor(p.thisPlayerModel);
            }
            var id = p.actualClientId;
            var flags=p==owner?body.State():link.Missing(id);
            bool prone=((p==owner?flags:link.Read(id))&Report.Prone)!=0;
            bool coil=(flags & Report.Spring)!=0;
            var lost=flags & (Report.Loss|Report.Head);
            byte sockets=p==owner?body.Prosthetics:(byte)(link.Pose(id)>>56);
            var covered=TraumaState.Covered(sockets);
            if(covered!=0 && p.isPlayerControlled && !p.isPlayerDead)
            {
                bool first=p==owner && !Native.Third && !body.Crawling && !body.Life.Down && !body.Carried;
                if(first && (covered&Report.LostArms)!=0) InspectFittings(p,sockets);
                prostheses.Show(p,sockets,first);
                MaskExternal(p,lost|covered);
            }
            var life=body.Life;
            float lean=p==owner && !body.Terminal && !life.Down?
                Mathf.Max(life.ShockFade,Mathf.Max(life.HeadTilt,Mathf.Max(life.Panic,life.Gasp))):0;
            if(lean>0 && p.gameplayCamera!=null)
            {
                var cam=p.gameplayCamera.transform;
                Save(cam);
                // Keep the aim ray stable even during shock and concussion.
                float height=Mathf.Max(0,cam.position.y-p.transform.position.y-.32f);
                cam.position+=Vector3.down*(Mathf.Min(height,1.08f)*Mathf.SmoothStep(0,1,life.Collapse));
                // Keep the pelvis and feet centred. Only the upper spine slumps.
                var trunk=p.thisPlayerModel!=null && p.thisPlayerModel.rootBone!=null?
                    p.thisPlayerModel.rootBone.Find("spine.001/spine.002"):null;
                if(!body.Crawling && trunk!=null && trunk!=p.transform && trunk.IsChildOf(p.transform) && !cam.IsChildOf(trunk) &&
                    (p.playerCollider==null || !p.playerCollider.transform.IsChildOf(trunk)) && (lost&Report.LostLegs)==0)
                {
                    Save(trunk);
                    trunk.rotation=Quaternion.AngleAxis(lean*7f,p.transform.forward)*
                        Quaternion.AngleAxis(lean*9f,p.transform.right)*trunk.rotation;
                }
            }
            bool down=p==owner?body.Life.Down:(link.Read(id)&Report.Down)!=0;
            if(!down && !p.isPlayerDead && p.isPlayerControlled && (lost&Report.Head)==0 &&
                !link.Passenger(id,out _) && falls.TryGetValue(p,out var rising) &&
                rising.Stand(this,p,p==owner,prone || (lost&Report.LostLegs)!=0))
            {
                activeFalls.Add(p);
                MaskExternal(p,lost);
                continue;
            }
            float blend=0;
            var hips=p.thisPlayerModel==null?null:p.thisPlayerModel.rootBone;
            if(p.isPlayerControlled && !p.isPlayerDead && !down && !link.Passenger(id,out _) &&
                (lost&(Report.LostLegs|Report.Head))==0 && hips!=null && hips!=p.transform &&
                hips.IsChildOf(p.transform) && (p.gameplayCamera==null || !p.gameplayCamera.transform.IsChildOf(hips))
                && (p.playerCollider==null || !p.playerCollider.transform.IsChildOf(hips)))
                blend=Locomotion(p,p==owner,p==owner?body.State():link.Read(id),prone,
                    p==owner?body.Prosthetics:(byte)(link.Pose(id)>>56));
            if(lost==0 && !down && blend==0 && !prone && !link.Passenger(id,out _)) continue;
            if (p.isPlayerDead)
            {
                var corpse = p.deadBody;
                if (corpse == null) continue;
                if (!corpses.TryGetValue(corpse,out var meshes))
                    corpses[corpse] = meshes = corpse.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                foreach (var mesh in meshes) Mask(mesh,null,coil?lost & ~Report.Head:lost);
                continue;
            }
            if (!p.isPlayerControlled) continue;
            MaskExternal(p,lost);

            var carrier = link.Passenger(id,out var whom) ? World.Player(whom) : null;
            var rescue=link.Mode(id);
            var partner=carrier==null?Cases.NoId:link.Partner(whom);
            var helper=partner==Cases.NoId?null:World.Player(partner);
            bool head = (lost & Report.Head) != 0;
            bool crawl = blend>0 || prone || (lost & Report.LostLegs) != 0;

            if(link.cot==id) continue;
            if (carrier == null && !head && !crawl && !down) continue;
            var bone = p.thisPlayerModel != null ? p.thisPlayerModel.rootBone : null;
            if (bone != null && bone != p.transform && bone.IsChildOf(p.transform) &&
                (p.gameplayCamera == null || !p.gameplayCamera.transform.IsChildOf(bone)) &&
                (p.playerCollider == null || !p.playerCollider.transform.IsChildOf(bone)))
            {
                if(head || (down && carrier==null))
                {
                    activeFalls.Add(p);
                    if(!falls.TryGetValue(p,out var fall) || fall.State!=lost || fall.Rising)
                    {
                        if(fall==null || fall.Rising) Effects.Fall(p.transform.position+Vector3.up*.25f);
                        fall?.Dispose();
                        falls[p]=fall=new Collapse(p,bone,lost);
                    }
                    fall.Apply(this);
                    if(p==owner && head) Visor.Body(p);
                }
                else
                {
                    Save(bone);
                    var axis = carrier != null ? carrier.transform : p.transform;
                    var pivot = p.transform.position + Vector3.up*.97f;
                    var cycle=crawl && !head && carrier==null?Advance(p,lost):null;
                    if(cycle!=null)
                    {
                        int start=poses.Count-1;
                        CrawlPose(p,bone,lost,cycle);
                        if((lost&Report.LostLegs)==0) BlendPose(start,blend);
                    }
                    else if(rescue==Rescue.Support)
                    {
                        var tilt=axis.rotation*Quaternion.Euler(7,0,14)*Quaternion.Inverse(p.transform.rotation);
                        bone.SetPositionAndRotation(pivot+tilt*(bone.position-pivot),tilt*bone.rotation);
                        var arm=bone.Find("spine.001/spine.002/spine.003");
                        if(arm!=null && p.playerBodyAnimator!=null && (lost&Report.LostLeftArm)==0)
                        {
                            if(!reach.TryGetValue(p.playerBodyAnimator,out var chain)) reach[p.playerBodyAnimator]=chain=ArmBones(p,p.playerBodyAnimator);
                            if(chain[0]!=null && chain[1]!=null && chain[2]!=null)
                                Reach(chain[0]!,chain[1]!,chain[2]!,axis.position+Vector3.up*1.48f-axis.forward*.1f,-axis.forward);
                        }
                    }
                    else if(rescue==Rescue.Drag || rescue==Rescue.Stretcher || rescue==Rescue.Litter)
                    {
                        bool pair=rescue==Rescue.Stretcher && helper!=null;
                        var direction=pair?axis.position-helper!.transform.position:axis.forward;
                        var orientation=direction.sqrMagnitude>.04f?Quaternion.LookRotation(direction,Vector3.up):axis.rotation;
                        var bed=(pair?TraumaWorld.Position(axis,rescue,helper):p.transform.position)+Vector3.up*(pair?.86f:rescue==Rescue.Litter?.48f:0);
                        if(pair || rescue==Rescue.Litter) TraumaWorld.DrawStretcher(id,bed,orientation,pair?direction.magnitude:2.1f);
                        var turn=orientation*Quaternion.Euler(-90,0,180)*Quaternion.Inverse(p.transform.rotation);
                        bone.SetPositionAndRotation(bed+Vector3.up*.21f+turn*(bone.position-pivot),turn*bone.rotation);
                    }
                    else
                    {
                        var centre=axis.position+Vector3.up*1.12f+axis.forward*.48f;
                        var turn=axis.rotation*Quaternion.Euler(0f,0f,-83f)*Quaternion.Inverse(p.transform.rotation);
                        bone.SetPositionAndRotation(centre+turn*(bone.position-pivot),turn*bone.rotation);
                    }
                }
            }

            if(coil && head) spiral.Draw(p,bone);
            if (p != owner || p.gameplayCamera == null || (down && !head)) continue;
            var camera = p.gameplayCamera.transform;
            Save(camera);
            if (head)
            {
                if (p.thisPlayerModelArms != null && !p.thisPlayerModelArms.forceRenderingOff)
                {
                    hiddenSleeves = p.thisPlayerModelArms;
                    hiddenSleeves.forceRenderingOff = true;
                }
                var helmet = TraumaWorld.Helmet(id);
                if (helmet != null)
                {
                    if(Native.Third)
                    {
                        var focus=Vector3.Lerp(helmet.position,p.transform.position+Vector3.up*.55f,.5f);
                        var dir=(-p.transform.forward+Vector3.up*.55f).normalized;
                        float distance=Physics.SphereCast(focus,.1f,dir,out var wall,2.7f,
                            round.collidersAndRoomMaskAndDefault,QueryTriggerInteraction.Ignore)?Mathf.Max(.12f,wall.distance-.1f):2.7f;
                        camera.SetPositionAndRotation(focus+dir*distance,Quaternion.LookRotation(-dir));
                        continue;
                    }
                    var before=camera.rotation;
                    var origin=camera.position;
                    camera.SetPositionAndRotation(helmet.TransformPoint(new Vector3(0,.035f,.055f)),helmet.rotation);
                    if(p.localVisor!=null && !p.localVisor.IsChildOf(camera) && !camera.IsChildOf(p.localVisor))
                    {
                        visor=p.localVisor;
                        Save(visor);
                        var delta=camera.rotation*Quaternion.Inverse(before);
                        visorPose=delta*visor.rotation;
                        visor.SetPositionAndRotation(camera.position+delta*(visor.position-origin),visorPose);
                        eye=p.gameplayCamera;
                        UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering+=BeforeCamera;
                    }
                }
            }
            else if (carrier != null)
                camera.position=rescue==Rescue.Drag?p.transform.position+Vector3.up*.38f:
                    rescue==Rescue.Litter?p.transform.position+Vector3.up*.88f:
                    rescue==Rescue.Stretcher?p.transform.position+Vector3.up*1.26f:
                    rescue==Rescue.Support?p.transform.position+Vector3.up*1.48f:
                    carrier.transform.position+Vector3.up*1.56f-carrier.transform.forward*.45f;
            else
            {
                int start=poses.Count-1;
                CrawlView(p,camera);
                if((lost&Report.LostLegs)==0) BlendPose(start,blend);
            }
        }
        foreach(var p in round.allPlayerScripts)
        {
            if(p==null || !p.isPlayerControlled || p.isPlayerDead) continue;
            if(healthy && p==owner) continue;
            var loss=p==owner?body.State():link.Read(p.actualClientId);
            Tend(p,p==owner && !Native.Third && !body.Crawling,loss,
                p==owner?Medicine.Pose(body):link.Pose(p.actualClientId),p==owner?body.Progress:-1);
            Tremor(p,p==owner && !Native.Third,p==owner?body.Life.Stage:link.Stage(p.actualClientId),loss,
                p==owner?body.Life.Toxicity:TraumaState.DoseStage(link.Reading(p.actualClientId)));
            if(!p.isHoldingObject) continue;
            if(p!=owner) loss=link.Missing(p.actualClientId)|(loss&Report.Prone);
            if((loss&Report.Head)==0) HeldPose(p,p==owner,loss);
        }
        prostheses.End();
        Plugin.Instance?.trails.MaskEnemies(this);
        MaskMimics();
        foreach(var target in wristTargets) target.hand.rotation=target.rotation;
        foreach(var item in mirrors)
        {
            if(item.Key==null || !seen.Contains(item.Key)) continue;
            if(owner!=null && Native.Third && item.Key==owner.thisPlayerModelArms) continue;
            if(owner!=null && (item.Key==owner.thisPlayerModel || item.Key==owner.thisPlayerModelLOD1 || item.Key==owner.thisPlayerModelLOD2)) continue;
            item.Value.Render(item.Key);
        }
        foreach(var pair in mirrors) pair.Value.EndFrame();
        expired.Clear();
        foreach(var pair in falls) if(!activeFalls.Contains(pair.Key)) expired.Add(pair.Key);
        foreach(var key in expired) { falls[key].Dispose(); falls.Remove(key); }
        old.Clear();
        foreach (var pair in skins)
            if (pair.Key == null || !seen.Contains(pair.Key)) old.Add(pair.Key!);
        foreach (var mesh in old) { skins[mesh].Restore(mesh); skins.Remove(mesh); }
    }

    readonly ProstheticView prostheses=new();
    internal void Close()
    {
        prostheses.Begin(); prostheses.End();
        Restore();
        ResetSleeves();


        foreach (var x in skins) x.Value.Restore(x.Key);
        skins.Clear();
        foreach(var suit in originalSuits)
            if(suit.Key!=null && suit.Key.sharedMesh!=null && packs.ContainsKey(suit.Key.sharedMesh)) suit.Key.sharedMesh=suit.Value;
        originalSuits.Clear();
        foreach(var mesh in packs.Keys) Object.Destroy(mesh);
        packs.Clear();
        foreach(var mesh in cotSuits.Values) Object.Destroy(mesh);
        cotSuits.Clear();
        spiral.Clear();
        corpses.Clear();
        locations.Clear();reach.Clear();wrists.Clear();leftHands.Clear();palms.Clear();
        strides.Clear(); motion.Clear();fixedLimbs.Clear();
        foreach(var fall in falls.Values) fall.Dispose();
        falls.Clear();
        foreach(var sample in samples.Values) Object.Destroy(sample);
        samples.Clear();
        supportMasks.Clear();
        measured.Clear();
        seen.Clear();
    }
}

internal sealed class LiveFont
{
    private Font? created;
    internal void Match(GUIStyle style)
    {
        var hud = HUDManager.Instance;
        if (hud != null && hud.chatText != null && hud.chatText.font != null)
        {
            var face = hud.chatText.font.sourceFontFile;
            if (face != null && face.HasCharacter('A')) { style.font = face; return; }
        }
        created = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Lucida Console", "DejaVu Sans Mono", "Arial" },18);
        if (created != null) style.font = created;
    }

    internal static void Fit(GUIStyle style, float width, string text)
    {
        var contents = new GUIContent(text);
        float measured = style.CalcSize(contents).x;
        if (measured > width)
            style.fontSize = Mathf.Max(8,Mathf.FloorToInt(style.fontSize * width / measured));
    }

    internal void Close() { if (created != null) Object.Destroy(created); created = null; }
}

// Filter only the look action read by the local controller, leaving UI input untouched.
[HarmonyLib.HarmonyPatch(typeof(PlayerControllerB),"PlayerLookInput")]
internal static class WeightedLook
{
    static float gain = 1;
    static int lastFrame;
    static IEnumerable<HarmonyLib.CodeInstruction> Transpiler(IEnumerable<HarmonyLib.CodeInstruction> instructions)
    {
        foreach(var instruction in instructions)
        {
            yield return instruction;
            // Substitute on the evaluation stack only. Never edit the user's settings.
            if (instruction.opcode == System.Reflection.Emit.OpCodes.Ldfld &&
                instruction.operand is System.Reflection.FieldInfo field &&
                field.Name == "lookSensitivity" && field.FieldType == typeof(int))
            {
                yield return new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                yield return new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Call,
                    HarmonyLib.AccessTools.Method(typeof(WeightedLook),nameof(Sensitivity)));
            }
            if(instruction.operand is System.Reflection.MethodInfo method &&
                method.Name=="ReadValue" && method.ReturnType==typeof(Vector2))
            {
                yield return new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Ldarg_0);
                yield return new HarmonyLib.CodeInstruction(System.Reflection.Emit.OpCodes.Call,
                    HarmonyLib.AccessTools.Method(typeof(WeightedLook),nameof(Filter)));
            }
        }
    }

    static int Sensitivity(int value, PlayerControllerB player) =>
        Plugin.StateFor(player)==null ? value : RecoveryRules.Sensitivity(value);

    static Vector2 Filter(Vector2 delta,PlayerControllerB player)
    {
        var life=Plugin.StateFor(player)?.Life;
        if(life==null) return delta;
        gain=RecoveryRules.Gain(Time.frameCount-lastFrame>1?1:gain,life.Distress,Time.deltaTime);
        lastFrame=Time.frameCount;
        return delta*gain;
    }
}
