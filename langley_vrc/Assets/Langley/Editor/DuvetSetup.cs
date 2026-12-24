using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string DuvetRoot="Grey Duvet";
        static RenderTexture QuiltState(string name)
        {
            string path=Root+"/"+name+".renderTexture";
            var rt=AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
            if(rt) return rt;
            bool contact=name=="DuvetContact";
            rt=contact ? new RenderTexture(64,80,0,RenderTextureFormat.R8,RenderTextureReadWrite.Linear)
                       : new RenderTexture(32,65,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            rt.filterMode=contact?FilterMode.Bilinear:FilterMode.Point;
            rt.wrapMode=TextureWrapMode.Clamp;
            rt.useMipMap=false;
            rt.autoGenerateMips=false;
            AssetDatabase.CreateAsset(rt,path);
            return rt;
        }

        static Camera BodyDepth(Transform bed,bool above)
        {
            string name=above?"DuvetAbove":"DuvetBelow";
            string path=Root+"/"+name+".renderTexture";
            var depth=AssetDatabase.LoadAssetAtPath<RenderTexture>(path);
            if(!depth)
            {
                depth=new RenderTexture(96,128,24,RenderTextureFormat.Depth,RenderTextureReadWrite.Linear);
                depth.filterMode=FilterMode.Point;
                depth.wrapMode=TextureWrapMode.Clamp;
                depth.useMipMap=false;
                depth.autoGenerateMips=false;
                AssetDatabase.CreateAsset(depth,path);
            }
            var t=bed.Find(name);
            if(!t) t=new GameObject(name,typeof(Camera)).transform;
            t.SetParent(bed,false);
            // Camera frusta cover [-.35, 1.25] metres above the mattress.
            t.localPosition=Vector3.up*(above?1.26f:-.36f);
            t.localRotation=Quaternion.Euler(above?90:-90,0,0);
            var view=t.GetComponent<Camera>();
            view.enabled=false;
            view.orthographic=true;
            view.orthographicSize=1.04f;
            view.nearClipPlane=.01f;
            view.farClipPlane=1.61f;
            view.clearFlags=CameraClearFlags.SolidColor;
            view.backgroundColor=Color.black;
            view.allowHDR=false;
            view.allowMSAA=false;
            view.useOcclusionCulling=false;
            view.stereoTargetEye=StereoTargetEyeMask.None;
            view.cullingMask=LayerMask.GetMask("Player","PlayerLocal","MirrorReflection");
            view.targetTexture=depth;
            EditorUtility.SetDirty(view);
            return view;
        }

        static Mesh QuiltGrid()
        {
            const string path=Root+"/DuvetGrid.asset";
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(!mesh) { mesh=new Mesh(); AssetDatabase.CreateAsset(mesh,path); }
            // Encoded pattern coordinates. Both shells share a pinched border.
            const int n=63;
            var p=new Vector3[n*n*2];
            var tris=new int[(n-1)*(n-1)*12];
            int k=0;
            for(int side=0;side<=1;side++)
            for(int z=0;z<n;z++)
            for(int x=0;x<n;x++)
            {
                int v=side*n*n+z*n+x;
                p[v]=new Vector3(x/(n-1f),side==0?1:-1,z/(n-1f));
                if(x==n-1 || z==n-1) continue;
                tris[k++]=v; tris[k++]=v+n; tris[k++]=v+1;
                tris[k++]=v+1; tris[k++]=v+n; tris[k++]=v+n+1;
            }
            mesh.Clear();
            mesh.vertices=p;
            mesh.triangles=tris;
            mesh.bounds=new Bounds(new Vector3(0,.6f,0),new Vector3(1.61f,1.38f,2.15f));
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        // Pre-settle the procedural seed once. Never show the intersecting
        // construction pose, including in edit mode or on the first VR frame.
        static Texture2D SettledFold(Material source)
        {
            var path=Root+"/Textures/DuvetRest.asset";
            var rest=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if(!rest)
            {
                rest=new Texture2D(32,32,TextureFormat.RGBAFloat,false,true);
                rest.filterMode=FilterMode.Point;
                rest.wrapMode=TextureWrapMode.Clamp;
                AssetDatabase.CreateAsset(rest,path);
            }
            var prev=RenderTexture.active;
            var a=RenderTexture.GetTemporary(32,65,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            var b=RenderTexture.GetTemporary(a.descriptor);
            var m=new Material(source);
            var staging=new Texture2D(32,65,TextureFormat.RGBAFloat,false,true);
            try
            {
                m.SetFloat("_Seed",1);
                m.SetFloat("_Flat",0);
                m.SetFloat("_HasDepth",0);
                m.SetInt("_VBD",0);
                m.SetVector("_Left",Vector4.zero);
                m.SetVector("_Right",Vector4.zero);
                Graphics.Blit(b,a,m,0);
                for(int step=0;step<150;step++)
                {
                    Graphics.Blit(a,b,m,1);
                    for(int i=0;i<3;i++)
                    {
                        Graphics.Blit(b,a,m,2);
                        Graphics.Blit(a,b,m,i==2?3:2);
                    }
                    Graphics.Blit(b,a,m,5);
                }
                RenderTexture.active=a;
                staging.ReadPixels(new Rect(0,0,32,65),0,0,false);
                var pixels=staging.GetPixels();
                bool invert=pixels[2].a<0;
                for(int y=0;y<32;y++)
                for(int x=0;x<32;x++)
                {
                    var p=pixels[(invert?64-y:y)*32+x];
                    if(!(p.g>=.0379f && p.g<.5f && p.a>0))
                        throw new Exception($"Invalid initial fold at {x}, {y} {p:F4}");
                    rest.SetPixel(x,y,p);
                }
                rest.Apply();
                EditorUtility.SetDirty(rest);
                return rest;
            }
            finally
            {
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(a);
                RenderTexture.ReleaseTemporary(b);
                UnityEngine.Object.DestroyImmediate(staging);
                UnityEngine.Object.DestroyImmediate(m);
            }
        }

        static void FitDuvetButton(GameObject duvet, Transform geometry)
        {
            var key = FindMesh(geometry, "DuvetButton");
            var bounds = key.bounds;
            key.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(key);
            var centre = new Vector3(bounds.center.x, bounds.center.y, bounds.min.z);
            var box = duvet.GetComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = duvet.transform.InverseTransformPoint(centre + Vector3.forward * .006f);
            box.size = new Vector3(.096f, .064f, .012f);
            EditorUtility.SetDirty(box);

            var sim = duvet.GetComponent<Duvet>();
            var mark = duvet.transform.Find("Duvet ink");
            if (!mark) mark = PaintedQuad(duvet.transform, "Duvet ink", "DuvetInk", "Langley/LidInk").transform;
            mark.position = centre + Vector3.forward * .0007f;
            mark.rotation = Quaternion.Euler(0,180,0);
            mark.localScale = new Vector3(box.size.x, box.size.y, 1);
            sim.button = mark.GetComponent<Renderer>();
            // Only the ink is a button. The cloth uses a vertex-displaced simulation grid.
            UdonSharpEditorUtility.GetBackingUdonBehaviour(sim).OutlineRenderers = new[] { sim.button };
            sim.spreadIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/DuvetSpread.png");
            sim.foldIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/DuvetFold.png");
            if (!sim.spreadIcon || !sim.foldIcon) throw new Exception("Missing duvet ink textures");
            sim.button.sharedMaterial.mainTexture = sim.spreadIcon;
            EditorUtility.SetDirty(sim.button.sharedMaterial);
            UdonSharpEditorUtility.CopyProxyToUdon(sim);
            EditorUtility.SetDirty(sim);
            EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(sim));
        }

        [MenuItem("Langley/Set up interactive duvet")]
        public static void SetupDuvet()
        {
            var scene=OpenOrCreateRoom();
            var programPath=Root+"/Duvet.asset";
            if(!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(programPath))
            {
                var asset=ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript=AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/Duvet.cs");
                asset.ScriptVersion=UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset,programPath);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            var mattress=FindMesh(GameObject.Find("Room Geometry").transform,"Mattress").bounds;
            var obj=GameObject.Find(DuvetRoot);
            if(!obj) obj=new GameObject(DuvetRoot,typeof(MeshFilter),typeof(MeshRenderer),typeof(BoxCollider));
            obj.transform.position=mattress.center+Vector3.up*(mattress.extents.y+.010f);
            Debug.Log($"Duvet base {obj.transform.position:F4} mattress {mattress.size:F4}");
            var r=obj.GetComponent<MeshRenderer>();
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.lightProbeUsage=LightProbeUsage.BlendProbes;
            r.allowOcclusionWhenDynamic=false;
            var cloth=DeskMaterial("DuvetFabric","Langley/DuvetFabric");
            cloth.SetTexture("_Crease",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/BedSheetCreaseNormal.png"));
            cloth.SetFloat("_Live",0);
            cloth.SetFloat("_Dusk",0);
            r.sharedMaterial=cloth;
            obj.GetComponent<MeshFilter>().sharedMesh=QuiltGrid();
            var sim=obj.GetComponent<Duvet>();
            if(!sim) sim=obj.AddUdonSharpComponent<Duvet>();
            FitDuvetButton(obj, GameObject.Find("Room Geometry").transform);
            sim.cover=r;
            sim.room=GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            sim.state=QuiltState("DuvetState");
            sim.scratch=QuiltState("DuvetScratch");
            sim.inertia=QuiltState("DuvetInertia");
            sim.shadow=QuiltState("DuvetContact");
            var solver=DeskMaterial("DuvetSolver","Langley/DuvetSolver");
            sim.solver=solver;
            var rest=SettledFold(solver);
            cloth.SetTexture("_Rest",rest);
            solver.SetTexture("_Rest",rest);
            EditorUtility.SetDirty(solver);
            EditorUtility.SetDirty(cloth);
            sim.above=BodyDepth(obj.transform,true);
            sim.below=BodyDepth(obj.transform,false);
            sim.solver.SetTexture("_Above",sim.above.targetTexture);
            sim.solver.SetTexture("_Below",sim.below.targetTexture);
            EditorUtility.SetDirty(sim.solver);
            UdonSharpEditorUtility.CopyProxyToUdon(sim);
            var udon=UdonSharpEditorUtility.GetBackingUdonBehaviour(sim);
            udon.interactText="整理被子 · 铺开 / 收拢";
            udon.proximity=2.4f;
            EditorUtility.SetDirty(udon);
            EditorUtility.SetDirty(sim);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            EditorSceneManager.SaveScene(scene);
            Debug.Log("Duvet saved");
        }

        public static void BuildDuvet()
        {
            SetupDuvet();
            VerifyDuvetBundle();
        }

        public static void VerifyDuvetBundle()
        {
            Measure(OpenOrCreateRoom());
            var bundle=AssetBundle.LoadFromFile(OutputPath("bundle/langley-room"));
            if(!bundle) throw new Exception("Windows scene bundle could not be reloaded");
            try
            {
                var scenes=bundle.GetAllScenePaths();
                if(!bundle.isStreamedSceneAssetBundle || Array.IndexOf(scenes,ScenePath)<0)
                    throw new Exception("Missing room in Windows build");
                Debug.Log("Verified local Windows bundle reload: "+string.Join(", ",scenes));
            }
            finally { bundle.Unload(true); }
        }
    }
}
