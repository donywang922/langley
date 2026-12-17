using System;
using System.Collections.Generic;
using System.Linq;
using QvPen.UdonScript;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string StationName = "GN7100 Markers";
        const string QvPrefab = "Packages/net.ureishi.qvpen/Prefab/PenManager.prefab";
        static readonly string[] Hues = { "Coral", "Orange", "Gold", "Green", "", "Blue", "Violet", "Black", "White" };
        static readonly Color[] Inks = {
            new Color32(224,38,51,255), new Color32(247,109,25,255), new Color32(250,202,24,255),
            new Color32(36,168,81,255), new Color32(9,180,196,255), new Color32(40,86,228,255),
            new Color32(143,65,206,255), new Color32(27,26,32,255), new Color32(246,245,236,255)
        };

        // Blender rigid-body rest poses, left to right by cap. Millimetres relative to the box.
        static readonly (Vector3 center, Vector3 tip, Vector3 up)[] Rest = {
            (new Vector3(24.31062f,69.80035f,-43.03322f), new Vector3(0.07493f,0.98065f,-0.18084f), new Vector3(0.99709f,-0.07619f,0.0f)),
            (new Vector3(11.71401f,68.541f,-24.67973f), new Vector3(0.27729f,0.95463f,-0.10855f), new Vector3(-0.9606f,0.27326f,-0.05069f)),
            (new Vector3(16.99674f,63.137f,2.0091f), new Vector3(-0.19452f,0.85942f,-0.47283f), new Vector3(0.91404f,-0.0161f,-0.40531f)),
            (new Vector3(29.17993f,70.17487f,-15.57883f), new Vector3(0.0059f,0.99998f,3e-05f), new Vector3(0.91943f,-0.00541f,-0.39322f)),
            (new Vector3(19.26555f,64.05714f,23.59766f), new Vector3(-0.02218f,0.87503f,-0.48356f), new Vector3(-0.93826f,0.14881f,0.3123f)),
            (new Vector3(-2.41435f,66.50994f,-29.99241f), new Vector3(-0.09673f,0.91738f,0.38608f), new Vector3(0.93234f,-0.05226f,0.35778f)),
            (new Vector3(0.46834f,69.65225f,13.05069f), new Vector3(-0.14775f,0.9774f,0.15119f), new Vector3(0.87469f,0.05779f,0.48122f)),
            (new Vector3(1.88243f,69.7442f,29.17734f), new Vector3(-0.11523f,0.97942f,0.16571f), new Vector3(0.61162f,0.2014f,-0.76509f)),
            (new Vector3(-0.2989f,69.97674f,46.71259f), new Vector3(-0.12439f,0.98492f,0.12025f), new Vector3(0.44929f,0.16397f,-0.87821f)),
        };

        // Project the two rows onto the 56 mm flap. Multiplicative ink retains its light and paper colour.
        static void PrintButton(Transform button, int column, bool reset, Material ink)
        {
            button.Find("Canvas").gameObject.SetActive(false);
            button.localPosition = Vector3.up * (reset ? .011f : -.011f);
            button.localScale = Vector3.one;
            var hit = button.GetComponent<BoxCollider>();
            hit.size = new Vector3(.0131f,.020f,.001f);
            var canvas = new GameObject("Ink",typeof(RectTransform),typeof(Canvas)).GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.transform.SetParent(button,false);
            var rect = (RectTransform)canvas.transform;
            rect.sizeDelta = new Vector2(112,128);
            rect.localScale = Vector3.one * .000117f;
            var mark = canvas.gameObject.AddComponent<UnityEngine.UI.RawImage>();
            mark.raycastTarget = false;
            mark.texture = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/LidInk.png");
            mark.uvRect = new Rect(column*112f/1024,reset ? .5f : 0,112f/1024,.5f);
            mark.material = ink;
        }

        static GameObject Station(Scene scene) =>
            scene.GetRootGameObjects().SingleOrDefault(o => o.name == StationName);

        static IEnumerable<MeshRenderer> MarkerRenderers(Scene scene)
        {
            var station = Station(scene);
            if (!station) yield break;
            foreach (var marker in station.GetComponentsInChildren<MarkerPresentation>())
            {
                yield return marker.pen.transform.Find("Mesh").GetComponent<MeshRenderer>();
                yield return marker.cap.GetComponent<MeshRenderer>();
            }
        }

        static void EnsureMarkers(Scene scene, Transform geometry)
        {
            var previous = Station(scene);
            if (previous && previous.transform.childCount == Hues.Length) return;
            if (previous)
            {
                if (previous.transform.childCount != 4 || previous.GetComponentsInChildren<MarkerPresentation>().Length != 4)
                    throw new InvalidOperationException("Unexpected custom marker station");
                Object.DestroyImmediate(previous);
            }
            const string inkPath = MaterialFolder+"/LidInk.mat";
            var ink = AssetDatabase.LoadAssetAtPath<Material>(inkPath);
            if (!ink)
            {
                ink = new Material(Shader.Find("Langley/LidInk"));
                AssetDatabase.CreateAsset(ink,inkPath);
            }
            var path = Root + "/MarkerPresentation.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/MarkerPresentation.cs");
                program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(program,path);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            var source = AssetDatabase.LoadAssetAtPath<GameObject>(QvPrefab);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory + "GN7100.fbx");
            var parts = model.GetComponentsInChildren<MeshFilter>().ToDictionary(m => m.name,m => m.sharedMesh);
            var box = FindMesh(geometry,"P_MarkerBox").transform;
            var station = new GameObject(StationName).transform;
            station.position = box.position;
            for (int i = 0; i < Hues.Length; i++)
            {
                var root = (GameObject)PrefabUtility.InstantiatePrefab(source,station);
                PrefabUtility.UnpackPrefabInstance(root,PrefabUnpackMode.Completely,InteractionMode.AutomatedAction);
                root.name = "GN7100 " + (Hues[i] == "" ? "Cyan" : Hues[i]);
                root.transform.localPosition = Rest[i].center*.001f;
                var manager = root.GetComponent<QvPen_PenManager>();
                manager.inkWidth = .003f;
                var color = Inks[i];
                manager.colorGradient = new Gradient();
                manager.colorGradient.SetKeys(new[] { new GradientColorKey(color,0), new GradientColorKey(color,1) },
                    new[] { new GradientAlphaKey(1,0), new GradientAlphaKey(1,1) });
                var pen = root.GetComponentInChildren<QvPen_Pen>();
                var grip = pen.transform;
                grip.localScale = Vector3.one * (137f/140f);
                grip.localPosition = Vector3.zero;
                grip.localRotation = Quaternion.LookRotation(Rest[i].tip,Rest[i].up);
                grip.Find("InkPosition").localPosition = Vector3.forward * .0558f;
                grip.Find("InkPosition/InkPositionChild/Pointer").localScale = Vector3.one * .038f;
                var collider = pen.GetComponent<CapsuleCollider>();
                collider.height = .140f;
                collider.radius = .0073f;
                pen.GetComponent<VRCPickup>().proximity = .25f;

                var body = grip.Find("Mesh");
                var cap = new GameObject("Cap",typeof(MeshFilter),typeof(MeshRenderer)).transform;
                cap.SetParent(grip,false);
                cap.gameObject.layer = body.gameObject.layer;
                var mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("P_Marker"+Hues[i]));
                if (!mat || !mat.mainTexture) throw new InvalidOperationException("Missing marker color " + i);
                foreach (var part in new[] { body, cap })
                {
                    part.localPosition = Vector3.zero;
                    part.localRotation = Quaternion.identity;
                    part.localScale = Vector3.one;
                    part.GetComponent<MeshFilter>().sharedMesh = parts[part == cap ? "Cap" : "Barrel"];
                    var renderer = part.GetComponent<MeshRenderer>();
                    renderer.sharedMaterials = new[] { mat };
                    renderer.receiveGI = ReceiveGI.LightProbes;
                    renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
                    renderer.shadowCastingMode = ShadowCastingMode.On;
                    part.gameObject.isStatic = false;
                }
                cap.name = "P_PenCap"+i;

                var ui = root.transform.Find("Bureau/UI");
                var rise = new Vector3(-.020978f,.051922f,0);
                var outward = Vector3.Cross(rise, Vector3.forward).normalized;
                ui.position = box.position + new Vector3(-.015998f,.1453f,(i-4)*.01355f)
                              + rise*.50f + outward*.00028f;
                ui.rotation = Quaternion.LookRotation(-outward, rise);
                var clear = ui.Find("Clear");
                Object.DestroyImmediate(clear.GetComponent<PositionConstraint>());
                Object.DestroyImmediate(clear.GetComponent<RotationConstraint>());
                PrintButton(clear,i,false,ink);
                PrintButton(ui.Find("Respawn"),i,true,ink);
                ui.Find("UI_InUse/Canvas").gameObject.SetActive(false);
                var marker = root.AddUdonSharpComponent<MarkerPresentation>();
                marker.box = box;
                marker.menu = ui.gameObject;
                marker.pen = pen;
                marker.cap = cap;
                ui.gameObject.SetActive(false);
                foreach (var proxy in root.GetComponentsInChildren<UdonSharpBehaviour>(true))
                {
                    UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                    EditorUtility.SetDirty(proxy);
                    EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy));
                }
                Debug.Log($"GN7100 {i} barrel bounds {body.GetComponent<Renderer>().bounds}, cap {cap.GetComponent<Renderer>().bounds}");
            }
        }
    }
}
