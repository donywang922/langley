using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string YoYoRoot = "LeShare X3";

        public static void BuildYoYo()
        {
            var scene = OpenOrCreateRoom();
            AssetDatabase.ImportAsset(Root+"/Textures/YoYo.png",ImportAssetOptions.ForceUpdate);
            SetupYoYo(GameObject.Find("Room Geometry").transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            InspectYoYo();
            Measure(scene);
        }

        static void SetupYoYo(Transform geometry)
        {
            const string path = Root + "/YoYo.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/YoYo.cs");
                asset.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset,path);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();

            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory+"YoYo.fbx");
            Mesh mesh = prefab.GetComponentInChildren<MeshFilter>().sharedMesh;
            Debug.Log($"X3 bounds {mesh.bounds.size:F5} triangles {mesh.triangles.Length/3}");
            if (mesh.subMeshCount != 1 || mesh.colors.Length == 0 ||
                Mathf.Abs(mesh.bounds.size.y-.0427f) > .0004f || Mathf.Abs(mesh.bounds.size.z-.0568f) > .0004f)
                throw new System.Exception("Invalid X3 axes, scale or vertex colours");
            var finish = DeskMaterial("YoYo","Langley/YoYo");
            finish.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/YoYo.png");
            var root = GameObject.Find(YoYoRoot);
            if (!root)
            {
                root = new GameObject(YoYoRoot,typeof(SphereCollider),typeof(Rigidbody),typeof(VRCPickup));
                root.AddUdonSharpComponent<YoYo>();
                new GameObject("X3",typeof(MeshFilter),typeof(MeshRenderer)).transform.SetParent(root.transform,false);
                new GameObject("String",typeof(LineRenderer)).transform.SetParent(root.transform,false);
            }
            root.layer = LayerMask.NameToLayer("Pickup");
            root.GetComponent<SphereCollider>().radius = .034f;
            var rb = root.GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            rb.mass = .065f;
            var y = root.GetComponent<YoYo>();
            y.home = root.transform.position = new Vector3(.54f,FindMesh(geometry,"CarpetFloor").bounds.max.y+.02135f,1.76f);
            y.room = GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            y.grip = root.GetComponent<VRCPickup>();
            y.grip.proximity = 1.5f;
            y.grip.InteractionText = "LeShare X3 · 甩手出球";
            y.grip.UseText = "另一手勾绳后按扳机捏绳";
            y.grip.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
            y.spool = root.GetComponentInChildren<MeshRenderer>();
            y.spool.GetComponent<MeshFilter>().sharedMesh = mesh;
            y.spool.sharedMaterial = finish;
            y.spool.receiveGI = ReceiveGI.LightProbes;
            y.spool.allowOcclusionWhenDynamic = false;
            y.cord = root.GetComponentInChildren<LineRenderer>();
            y.cord.useWorldSpace = true;
            y.cord.positionCount = 13;
            y.cord.startWidth = y.cord.endWidth = .0015f;
            y.cord.numCornerVertices = 2;
            y.cord.sharedMaterial = DeskMaterial("YoYoString","Sprites/Default");
            y.cord.startColor = y.cord.endColor = new Color(.69f,1,.04f);
            y.cord.shadowCastingMode = ShadowCastingMode.Off;
            y.cord.enabled = false;
            UdonSharpEditorUtility.CopyProxyToUdon(y);
            EditorUtility.SetDirty(y);
            EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(y));
        }

        public static void InspectYoYo()
        {
            OpenOrCreateRoom();
            var y = GameObject.Find(YoYoRoot).GetComponent<YoYo>();
            var view = new GameObject("Inspect X3").AddComponent<Camera>();
            try
            {
                CaptureView(view,y.home+new Vector3(-.09f,.116f,-.086f),y.home,32,"x3.jpg");
                CaptureView(view,y.home+new Vector3(.135f,.038f,-.073f),y.home,31,"x3-side.jpg");
                CaptureView(view,y.home+new Vector3(.57f,.41f,.07f),y.home,51,"x3-floor.jpg");
            }
            finally { Object.DestroyImmediate(view.gameObject); }
        }
    }
}
