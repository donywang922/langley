using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UdonSharp;
using UdonSharpEditor;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string ChairName = "Vinsetto Office Chair";
        const string ChairGrip = "Vinsetto Headrest";

        // Staging is only needed when regenerating geometry in Blender. The
        // scene and subsequent room updates use the committed native meshes.
        static void ReadChairMesh(string key)
        {
            string source = OutputPath("chair_throw/" + key + ".bin");
            if (!File.Exists(source)) return;
            using var r = new BinaryReader(File.OpenRead(source));
            int n = r.ReadInt32(), m = r.ReadInt32();
            var p = new Vector3[n];
            var normal = new Vector3[n];
            var uv = new Vector2[n];
            var uv2 = new Vector2[n];
            var color = new Color[n];
            var tri = new int[m];
            Vector3 Read3() => new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            for (int i = 0; i < n; ++i)
            {
                p[i] = Read3();
                normal[i] = Read3();
                uv[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
                uv2[i] = new Vector2(r.ReadSingle(),r.ReadSingle());
                color[i] = new Color(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
            }
            for (int i = 0; i < m; ++i) tri[i] = r.ReadInt32();
            string path = RoomImport.MeshDirectory + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (!mesh)
            {
                mesh = new Mesh { name=key };
                AssetDatabase.CreateAsset(mesh,path);
            }
            mesh.Clear();
            mesh.vertices = p;
            mesh.normals = normal;
            mesh.uv = uv;
            mesh.uv2 = uv2;
            mesh.colors = color;
            mesh.triangles = tri;
            if (key=="BunnyThrow")
            {
                var bounds = mesh.bounds;
                bounds.Expand(.17f);
                mesh.bounds = bounds;
            }
            EditorUtility.SetDirty(mesh);
        }

        [MenuItem("Langley/Set up Vinsetto and throw")]
        public static void BuildChair()
        {
            var scene = OpenOrCreateRoom();
            foreach (var key in new[]{"VinsettoBase","VinsettoSeat","BunnyThrow"}) ReadChairMesh(key);
            SetupChair(GameObject.Find("Room Geometry").transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            InspectChair();
        }

        static Vector4 Footprint(Bounds b) => new Vector4(b.min.x,b.min.z,b.max.x,b.max.z);
        static void SetupChair(Transform geometry)
        {
            const string path = Root + "/OfficeChair.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/OfficeChair.cs");
                program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(program,path);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();

            var grip = GameObject.Find(ChairGrip);
            if (!grip)
            {
                grip = new GameObject(ChairGrip,typeof(BoxCollider),typeof(Rigidbody),typeof(VRCPickup));
                grip.AddUdonSharpComponent<OfficeChair>();
            }
            var rig = grip.GetComponent<OfficeChair>();
            var root = GameObject.Find(ChairName);
            if (!root) root = new GameObject(ChairName);
            rig.carriage = root.transform;
            // The original DeskDevices instance contains a static chair.
            // Keep its source intact and persist the renderer override in this scene.
            var oldChair = FindMesh(geometry,"P_Vinsetto");
            oldChair.enabled = false;
            PrefabUtility.RecordPrefabInstancePropertyModifications(oldChair);
            var floor = FindMesh(geometry,"CarpetFloor").bounds;
            rig.roomEdges = Footprint(floor);
            string[] names={"ComputerDesk","SewingDesk","DrawerCabinet","BedFrame","Mattress",
                            "ClosetDoors","EntryDoor","P_Dell","Strix","P_Tenda","P_F15","P_NotebookBox"};
            rig.obstacles = new Vector4[names.Length];
            for (int i=0;i<names.Length;i++)
            {
                Bounds b=FindMesh(geometry,names[i]).bounds;
                rig.obstacles[i]=Footprint(b);
                Debug.Log($"Chair clearance {names[i]} {rig.obstacles[i]:F4}");
            }
            Debug.Log($"Chair room {rig.roomEdges:F4} carpet {floor.max.y}");
            root.transform.position = new Vector3(.98f,floor.max.y,1.025f);
            rig.swivel = root.transform.Find("Swivel");
            if (!rig.swivel)
            {
                rig.swivel = new GameObject("Swivel").transform;
                rig.swivel.SetParent(root.transform,false);
            }
            rig.swivel.localRotation = Quaternion.identity;
            rig.headrest = new Vector3(0,1.043f,.284f);
            rig.room = GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            rig.finish = DeskMaterial("Vinsetto","Langley/OfficeChair");
            rig.finish.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/ChairLever.png");
            rig.fleece = DeskMaterial("BunnyThrow","Langley/BunnyThrow");
            rig.fleece.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/Embroidery.png");
            BindPile(rig.fleece);
            rig.solver = DeskMaterial("ThrowMotion","Langley/ThrowMotion");
            const string crtPath = Root+"/ThrowMotion.renderTexture";
            var crt = AssetDatabase.LoadAssetAtPath<CustomRenderTexture>(crtPath);
            if (!crt)
            {
                crt = new CustomRenderTexture(161,101,RenderTextureFormat.ARGBHalf);
                AssetDatabase.CreateAsset(crt,crtPath);
            }
            crt.doubleBuffered = true;
            crt.material = rig.solver;
            crt.updateMode = CustomRenderTextureUpdateMode.OnDemand;
            crt.initializationMode = CustomRenderTextureUpdateMode.OnLoad;
            crt.initializationColor = Color.clear;
            crt.wrapMode = TextureWrapMode.Clamp;
            crt.filterMode = FilterMode.Bilinear;
            EditorUtility.SetDirty(crt);
            rig.motion = crt;
            rig.fleece.SetTexture("_Motion",crt);
            void Part(Transform parent, string key, Material mat)
            {
                var t = parent.Find(key);
                if (!t)
                {
                    t = new GameObject(key,typeof(MeshFilter),typeof(MeshRenderer)).transform;
                    t.SetParent(parent,false);
                }
                var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(RoomImport.MeshDirectory+key+".asset");
                if (!mesh || !mat.shader.isSupported) throw new Exception("Missing chair mesh/shader "+key);
                t.GetComponent<MeshFilter>().sharedMesh = mesh;
                var mr = t.GetComponent<MeshRenderer>();
                mr.sharedMaterial = mat;
                mr.allowOcclusionWhenDynamic = false;
                mr.receiveGI = ReceiveGI.LightProbes;
            }
            Part(root.transform,"VinsettoBase",rig.finish);
            Part(rig.swivel,"VinsettoSeat",rig.finish);
            Part(rig.swivel,"BunnyThrow",rig.fleece);
            var shadow = rig.swivel.Find("Carpet contact");
            if (!shadow)
            {
                shadow = new GameObject("Carpet contact",typeof(MeshFilter),typeof(MeshRenderer)).transform;
                shadow.SetParent(rig.swivel,false);
            }
            shadow.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
            shadow.localScale = new Vector3(1.35f,1.42f,1);
            shadow.localRotation = Quaternion.Euler(90,0,0);
            shadow.localPosition = new Vector3(0,.0005f,.067f);
            var contact = shadow.GetComponent<MeshRenderer>();
            contact.sharedMaterial = DeskMaterial("ChairContact","Langley/ChairContact");
            contact.shadowCastingMode = ShadowCastingMode.Off;
            contact.receiveShadows = false;
            contact.lightProbeUsage = LightProbeUsage.Off;
            grip.transform.SetPositionAndRotation(rig.swivel.TransformPoint(rig.headrest), rig.swivel.rotation);
            grip.layer = LayerMask.NameToLayer("Pickup");
            grip.GetComponent<BoxCollider>().size = new Vector3(.29f,.205f,.255f);
            var rb = grip.GetComponent<Rigidbody>();
            rb.useGravity = false;
            rb.isKinematic = true;
            var pickup = grip.GetComponent<VRCPickup>();
            pickup.proximity = 1.55f;
            pickup.InteractionText = "抓住头枕拖动办公椅";
            pickup.UseText = "按住旋转椅身";
            pickup.AutoHold = VRC_Pickup.AutoHoldMode.Yes;
            UdonSharpEditorUtility.CopyProxyToUdon(rig);
            EditorUtility.SetDirty(rig);
            EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(rig));
        }

        static void BindPile(Material fleece)
        {
            var pile=AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/FleecePile.png");
            if (!pile || pile.isDataSRGB || pile.mipmapCount<2 || pile.width!=1024)
                throw new Exception("Expected linear mipmapped fleece field");
            fleece.SetTexture("_Pile",pile);
            EditorUtility.SetDirty(fleece);
        }

        public static void InspectFleece()
        {
            OpenOrCreateRoom();
            var fleece=AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("BunnyThrow"));
            if (ShaderUtil.ShaderHasError(fleece.shader) || !fleece.shader.isSupported ||
                fleece.FindPass("FibreTips")<0 || !fleece.GetTexture("_Motion"))
                throw new Exception("Throw shading or motion is unavailable");
            BindPile(fleece);
            AssetDatabase.SaveAssetIfDirty(fleece);
            InspectChair();
            var view = new GameObject("Pile preview").AddComponent<Camera>();
            try
            {
                CaptureView(view,new Vector3(.866f,1.162f,1.815f),new Vector3(.98f,1.004f,1.49f),46,"chair_throw/fleece/close.jpg");
                CaptureView(view,new Vector3(1.456f,1.13f,1.92f),new Vector3(.98f,.96f,1.425f),38,"chair_throw/fleece/rim.jpg");
                Debug.Log("Fleece preview passed");
            }
            finally { UnityEngine.Object.DestroyImmediate(view.gameObject); }
        }

        public static void InspectChair()
        {
            OpenOrCreateRoom();
            var view = new GameObject("Chair preview").AddComponent<Camera>();
            try
            {
                CaptureView(view,new Vector3(1.37f,1.35f,2.95f),new Vector3(.97f,.58f,1.31f),51,"chair_throw/room.jpg");
                CaptureView(view,new Vector3(.92f,1.34f,2.12f),new Vector3(.98f,.99f,1.39f),45,"chair_throw/detail.jpg");
            }
            finally { UnityEngine.Object.DestroyImmediate(view.gameObject); }
        }
    }
}
