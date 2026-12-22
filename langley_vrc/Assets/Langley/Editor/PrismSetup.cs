using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string PrismName = "Prism";
        const string PrismPath = Root + "/Prism.prefab";
        const float PrismEdge = .020f; // provisional, IMG_8441-43 have no scale

        public static void BuildPrism()
        {
            var scene = EditorSceneManager.OpenScene(ScenePath);
            SetupPrism(GameObject.Find("Room Geometry").transform);
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Prism save failed");
            InspectPrism();
        }

        static MeshRenderer PrismCube(Transform parent,string name,float size,Material material)
        {
            var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);
            Object.DestroyImmediate(cube.GetComponent<BoxCollider>());
            cube.name=name;
            cube.transform.SetParent(parent,false);
            cube.transform.localScale=Vector3.one*size;
            var r=cube.GetComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=ShadowCastingMode.Off;
            r.receiveShadows=false;
            r.lightProbeUsage=LightProbeUsage.Off;
            r.reflectionProbeUsage=size==PrismEdge ? ReflectionProbeUsage.Simple : ReflectionProbeUsage.Off;
            return r;
        }

        static void SetupPrism(Transform geometry)
        {
            const string path=Root+"/Prism.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var asset=ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript=AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/Prism.cs");
                asset.ScriptVersion=UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset,path);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            var lamp=GameObject.Find("Ceiling diffuser").transform.position;
            var glass=DeskMaterial("Prism","Langley/Prism");
            var beams=DeskMaterial("PrismLight","Langley/PrismLight");
            glass.SetVector("_Lamp",lamp);
            beams.SetVector("_Lamp",lamp);
            beams.SetFloat("_HalfSize",PrismEdge*.5f);
            if (!AssetDatabase.LoadAssetAtPath<GameObject>(PrismPath))
            {
                var source=new GameObject(PrismName,typeof(BoxCollider),typeof(Rigidbody),typeof(VRCPickup));
                source.layer=LayerMask.NameToLayer("Pickup");
                var box=source.GetComponent<BoxCollider>();
                box.size=Vector3.one*PrismEdge;
                box.contactOffset=.0005f;
                var prism=source.AddUdonSharpComponent<Prism>();
                prism.glass=PrismCube(source.transform,"Glass",PrismEdge,glass);
                prism.projection=PrismCube(source.transform,"Caustics",.65f,beams);
                prism.body=source.GetComponent<Rigidbody>();
                prism.body.mass=.020f;
                prism.body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                prism.grip=source.GetComponent<VRCPickup>();
                prism.grip.proximity=1.2f;
                prism.grip.allowManipulationWhenEquipped=true;
                prism.grip.OutlineRenderers=new[]{(MeshRenderer)prism.glass};
                prism.grip.InteractionText="合色棱镜";
                prism.grip.AutoHold=VRC_Pickup.AutoHoldMode.Yes;
                prism.lamp=lamp;
                UdonSharpEditorUtility.CopyProxyToUdon(prism);
                PrefabUtility.SaveAsPrefabAsset(source,PrismPath);
                Object.DestroyImmediate(source);
            }
            var root=GameObject.Find(PrismName);
            if (!root)
            {
                root=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrismPath));
                var desk=FindMesh(geometry,"ComputerDesk").bounds;
                root.transform.position=desk.max+new Vector3(-.114f,PrismEdge*.5f+.0001f,-.035f);
                root.transform.rotation=Quaternion.Euler(0,24,0);
            }
            var p=root.GetComponent<Prism>();
            p.lamp=lamp;
            p.room=GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            UdonSharpEditorUtility.CopyProxyToUdon(p);
            PrefabUtility.RecordPrefabInstancePropertyModifications(p);
            PrefabUtility.RecordPrefabInstancePropertyModifications(UdonSharpEditorUtility.GetBackingUdonBehaviour(p));

            // Request a depth buffer from built-in Forward even without a real-time sun.
            if (!GameObject.Find("Prism depth"))
            {
                var light=new GameObject("Prism depth").AddComponent<Light>();
                light.type=LightType.Directional;
                light.lightmapBakeType=LightmapBakeType.Realtime;
                light.transform.rotation=Quaternion.Euler(75,0,0);
                light.intensity=.001f;
                light.shadows=LightShadows.Hard;
                light.shadowStrength=0;
                light.shadowResolution=LightShadowResolution.Low;
            }
        }

        public static void PreviewPrism()
        {
            InspectPrism();
            EditorSceneManager.OpenScene(ScenePath);
            var t=GameObject.Find(PrismName).transform;
            var cam=new GameObject("Sweep").AddComponent<Camera>();
            var c=t.position;
            var start=t.rotation;
            try
            {
                for(int frame=0;frame<180;frame++)
                {
                    t.rotation=Quaternion.AngleAxis(frame*2,Vector3.up)*start;
                    CaptureView(cam,c+new Vector3(.037f,.052f,.095f),c,33,$"prism/sweep/{frame:D3}.jpg");
                }
            }
            finally
            {
                t.rotation=start;
                Object.DestroyImmediate(cam.gameObject);
            }
            Measure(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        }

        public static void InspectPrism()
        {
            EditorSceneManager.OpenScene(ScenePath);
            var g=GameObject.Find(PrismName);
            var p=g.GetComponent<Prism>();
            if(!p.room || !p.grip || !p.glass || !p.projection || !p.body)
                throw new Exception("Missing prism binding");
            var cam=new GameObject("Prism Preview").AddComponent<Camera>();
            var c=g.transform.position;
            try
            {
                CaptureView(cam,c+new Vector3(.037f,.052f,.095f),c,31,"prism/desk.jpg");
                CaptureView(cam,c+new Vector3(.15f,.29f,.37f),c,35,"prism/context.jpg");
                g.transform.rotation=Quaternion.Euler(0,61,0);
                CaptureView(cam,c+new Vector3(.037f,.052f,.095f),c,31,"prism/turn.jpg");
                g.transform.position=c=new Vector3(1.45f,1.36f,1.78f);
                g.transform.rotation=Quaternion.Euler(12,30,18);
                CaptureView(cam,c+new Vector3(.076f,.022f,-.09f),c,19,"prism/hand.jpg");
                g.transform.rotation=Quaternion.Euler(0,12,0);
                CaptureView(cam,c+new Vector3(.036f,-.023f,.12f),c,17,"prism/end.jpg");
                g.transform.rotation=Quaternion.Euler(35,52,0);
                CaptureView(cam,c+new Vector3(.018f,-.036f,.11f),c,22,"prism/tilt.jpg");
                foreach(var r in new[]{p.glass,p.projection})
                    if(ShaderUtil.ShaderHasError(r.sharedMaterial.shader)) throw new Exception("Shader error "+r.name);
            }
            finally { Object.DestroyImmediate(cam.gameObject); }
        }
    }
}
