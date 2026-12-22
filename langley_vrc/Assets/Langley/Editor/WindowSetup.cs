using System;
using System.Linq;
using System.IO;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;
using VRC.SDKBase;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string WindowRoot = "Window interactions";
        const string BlindGrip = "Blind lift";
        const string SashGrip = "Casement grip";

        [MenuItem("Langley/Set up window interactions")]
        public static void BuildWindow()
        {
            var scene = OpenOrCreateRoom();
            foreach (var key in new[] { "WindowBlinds", "WindowHandle" })
            {
                string path = Root + "/" + key + ".asset";
                if (AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path)) continue;
                var program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/" + key + ".cs");
                program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(program, path);
            }
            AssetDatabase.SaveAssets();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            var geometry = scene.GetRootGameObjects().Single(x => x.name == "Room Geometry").transform;
            var old = GameObject.Find(WindowRoot);
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject(WindowRoot).transform;
            var lift = WindowPickup(root, BlindGrip, "上下拖动百叶窗", new Vector3(.095f,.105f,.20f))
                .AddUdonSharpComponent<WindowBlinds>();
            var handle = WindowPickup(root, SashGrip, "抓住窗把手 · 向左或外推打开，向右或内拉关闭", new Vector3(.10f,.105f,.115f))
                .AddUdonSharpComponent<WindowHandle>();

            lift.blades = FindMesh(geometry, "Blinds");
            lift.day = lift.blades.sharedMaterial;
            lift.night = AssetDatabase.LoadAssetAtPath<Material>(NightFolder + "/Blinds.mat");
            lift.moving = DeskMaterial("WindowBlinds", "Langley/WindowBlinds");
            if (!lift.night || !lift.moving.shader.isSupported || ShaderUtil.ShaderHasError(lift.moving.shader))
                throw new Exception("Check blinds shader and existing room lighting");
            lift.moving.mainTexture = lift.day.mainTexture;
            lift.moving.SetTexture("_NightMap", lift.night.GetTexture("_NightMap"));
            lift.moving.SetVector("_NightST", lift.night.GetVector("_NightST"));
            lift.moving.SetFloat("_Lift", 0);
            lift.moving.SetFloat("_Dark", 0);
            lift.rest = new Vector3(.005f,.838f,1.049f);
            lift.transform.position = lift.rest;
            handle.blinds = lift;
            handle.grip = handle.GetComponent<BoxCollider>();
            handle.grip.enabled = false;
            lift.up = Enumerable.Range(1,3).Select(i => WindowClip("Blinds_Raise_0" + i)).ToArray();
            lift.down = Enumerable.Range(1,3).Select(i => WindowClip("Blinds_Lower_0" + i)).ToArray();
            lift.clatter = WindowAudio(root, "Blind slats", new Vector3(0,1.38f,1.48f));
            lift.clatter.volume = .32f;

            handle.rain = WindowAudio(root, "Outside rain", new Vector3(-.35f,1.36f,1.25f));
            handle.rain.clip = WindowClip("Rain_Loop");
            handle.rain.loop = true;
            handle.rain.volume = 0;
            handle.lowPass = handle.rain.gameObject.AddComponent<AudioLowPassFilter>();
            handle.lowPass.cutoffFrequency = 420;
            handle.lowPass.lowpassResonanceQ = 1;
            handle.room = GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            handle.oldGlass = FindMesh(geometry, "WindowGlass");
            handle.oldFrame = FindMesh(geometry, "WindowFrame");
            handle.enamel = DeskMaterial("WindowEnamel", "Standard");
            handle.enamel.SetFloat("_Glossiness", .46f);
            handle.enamel.color = Color.white;
            handle.enamel.mainTexture = lift.day.mainTexture;
            MakeCasement(root, handle);
            handle.transform.position = new Vector3(-.034f,handle.lever.position.y,handle.lever.position.z);
            handle.casement.SetActive(false); // keep the original renderers for edit mode and light baking
            foreach (var proxy in root.GetComponentsInChildren<UdonSharpBehaviour>())
            {
                UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                EditorUtility.SetDirty(proxy);
                EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy));
            }
            Debug.Log($"Window setup: sill {FindMesh(geometry,"WindowSill").bounds}, glass {handle.oldGlass.bounds}, blinds {lift.blades.bounds}");
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Cannot save window interactions");
        }

        static GameObject WindowPickup(Transform parent, string key, string prompt, Vector3 size)
        {
            var point = Node(parent, key, Vector3.zero).gameObject;
            point.layer = LayerMask.NameToLayer("Pickup");
            point.AddComponent<BoxCollider>().size = size;
            var body = point.AddComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            var pickup = point.AddComponent<VRCPickup>();
            pickup.proximity = 1.65f;
            pickup.InteractionText = prompt;
            pickup.AutoHold = VRC_Pickup.AutoHoldMode.No;
            return point;
        }

        static AudioClip WindowClip(string key)
        {
            string path = Root + "/" + key + ".wav";
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var settings = importer.defaultSampleSettings;
            if (settings.compressionFormat != AudioCompressionFormat.Vorbis || settings.quality != .42f)
            {
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = .42f;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (!clip || clip.channels != 1) throw new Exception("Expected mono window recording " + key);
            return clip;
        }

        static AudioSource WindowAudio(Transform root, string key, Vector3 position)
        {
            var audio = Node(root, key, position).gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1;
            audio.dopplerLevel = 0;
            audio.rolloffMode = AudioRolloffMode.Linear;
            audio.minDistance = .9f;
            audio.maxDistance = 5;
            var spatial = audio.gameObject.AddComponent<VRCSpatialAudioSource>();
            spatial.UseAudioSourceVolumeCurve = true;
            spatial.EnableSpatialization = true;
            spatial.Gain = 0;
            spatial.Near = .9f;
            spatial.Far = 5;
            return audio;
        }

        // The native meshes are saved with the project. Only regeneration needs
        // the optional Blender staging files, in Unity axes with reversed winding.
        static Mesh WindowMesh(string key)
        {
            string path = RoomImport.MeshDirectory + key + ".asset";
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            string source = OutputPath("window_sill/triple/" + key + ".bin");
            if (!File.Exists(source))
            {
                if (!mesh) throw new FileNotFoundException("Missing window mesh",path);
                return mesh;
            }
            using var input = new BinaryReader(File.OpenRead(source));
            int n = input.ReadInt32(), m = input.ReadInt32();
            Vector3 Read3() => new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            var positions = new Vector3[n];
            var normals = new Vector3[n];
            var uv = new Vector2[n];
            var indices = new int[m];
            for (int i=0; i<n; ++i)
            {
                positions[i] = Read3();
                normals[i] = Read3();
                uv[i] = new Vector2(input.ReadSingle(),input.ReadSingle());
            }
            for (int i=0; i<m; ++i) indices[i] = input.ReadInt32();
            if (!mesh)
            {
                mesh = new Mesh { name = key };
                AssetDatabase.CreateAsset(mesh,path);
            }
            mesh.Clear();
            mesh.vertices = positions;
            mesh.normals = normals;
            mesh.uv = uv;
            mesh.triangles = indices;
            EditorUtility.SetDirty(mesh);
            return mesh;
        }

        static void MakeCasement(Transform parent, WindowHandle handle)
        {
            var root = Node(parent,"Casement",Vector3.zero);
            handle.casement = root.gameObject;
            void Part(Transform t, string key, Material mat)
            {
                var go = new GameObject(key,typeof(MeshFilter),typeof(MeshRenderer));
                go.transform.SetParent(t,false);
                go.GetComponent<MeshFilter>().sharedMesh = WindowMesh(key);
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.allowOcclusionWhenDynamic = false;
                r.receiveGI = ReceiveGI.LightProbes;
            }

            // 5-照片-5.jpg: two uninterrupted fixed panes, a left-hinged leaf
            // with a curved lever. Keep WindowGlass as the player boundary.
            var glass = handle.oldGlass.sharedMaterial;
            Part(root,"WindowSurround",handle.enamel);
            Part(root,"WindowFixedPanes",glass);
            handle.hinge = Node(root,"Left sash",new Vector3(-.173f,1.43f,.989f));
            Part(handle.hinge,"WindowLeaf",handle.enamel);
            Part(handle.hinge,"WindowLeafGlass",glass);
            handle.lever = Node(handle.hinge,"Lever grip centre",new Vector3(-.084f,.988f,1.442f));
        }
    }
}
