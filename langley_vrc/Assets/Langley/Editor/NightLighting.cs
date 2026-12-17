using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string NightFolder = MaterialFolder + "/Night";

        sealed class NightSurface
        {
            public Renderer renderer;
            public Texture2D map;
            public Vector4 scaleOffset, probe;
        }

        // Keep the regular Unity bake as the initial state. Udon can change shared
        // materials but cannot replace LightmapSettings.lightmaps in this SDK.
        static List<NightSurface> BakeNight(Transform lights, MeshRenderer[] renderers, Material lamp)
        {
            if (!AssetDatabase.IsValidFolder(NightFolder))
                AssetDatabase.CreateFolder(MaterialFolder, "Night");
            var main = lights.Find("Ceiling diffuser").GetComponent<Light>();
            var bounce = lights.Find("Ceiling bounce").GetComponent<Light>();
            var window = lights.Find("Window dusk spill").GetComponent<Light>();
            var ambient = RenderSettings.ambientLight;
            var emission = lamp.GetColor("_EmissionColor");
            var windowColor = window.color;
            float windowPower = window.intensity;
            var sources = new GameObject("Night bake only");
            try
            {
                main.enabled = bounce.enabled = false;
                lamp.SetColor("_EmissionColor", Color.black);
                RenderSettings.ambientLight = new Color(.035f,.036f,.04f);
                window.color = new Color(1f,.95f,.83f);
                window.intensity = .39f;
                // IMG_8191/96 have a blue cast. The actual GameSir indicator is near white.
                AddPoint(sources.transform, "G7 SE white spill", new Vector3(.156f,.795f,.608f),
                    new Color(.99f,.995f,1f), .13f, .56f, .014f);
                AddPoint(sources.transform, "Case standby", new Vector3(.207f,1.217f,.042f),
                    new Color(1f,.29f,.08f), .068f, .38f, .019f);
                AddPoint(sources.transform, "Keyboard indicators", new Vector3(.94f,.77f,.465f),
                    Color.white, .005f, .21f, .008f);

                if (Lightmapping.isRunning || !Lightmapping.Bake())
                    throw new InvalidOperationException("Night bake failed");
                var maps = LightmapSettings.lightmaps;
                var copies = new Texture2D[maps.Length];
                for (int i = 0; i < maps.Length; ++i)
                {
                    var src = AssetDatabase.GetAssetPath(maps[i].lightmapColor);
                    var dest = $"{NightFolder}/Night-{i}.exr";
                    if (!File.Exists(dest))
                    {
                        if (!AssetDatabase.CopyAsset(src, dest))
                            throw new IOException("Cannot copy night lightmap " + src);
                    }
                    else
                    {
                        File.Copy(src, dest, true);
                        AssetDatabase.ImportAsset(dest, ImportAssetOptions.ForceUpdate);
                    }
                    copies[i] = AssetDatabase.LoadAssetAtPath<Texture2D>(dest);
                    if (!copies[i]) throw new IOException("Missing night lightmap " + dest);
                }

                CaptureDeskIrradiance();
                var night = new List<NightSurface>();
                foreach (var r in renderers)
                {
                    if (r.name == "WindowBackdrop" || r.name == "WindowGlass") continue;
                    var s = new NightSurface { renderer = r };
                    if (r.lightmapIndex >= 0 && r.lightmapIndex < copies.Length)
                    {
                        s.map = copies[r.lightmapIndex];
                        s.scaleOffset = r.lightmapScaleOffset;
                    }
                    else
                    {
                        LightProbes.GetInterpolatedProbe(r.bounds.center, r, out var sh);
                        var samples = new Color[3];
                        sh.Evaluate(new[] { Vector3.up, Vector3.forward, Vector3.left }, samples);
                        var c = (samples[0] + samples[1] + samples[2]) / 3;
                        float floor = r.name == "GameSir" ? .024f : .005f;
                        s.probe = new Vector4(Mathf.Max(c.r,floor), Mathf.Max(c.g,floor), Mathf.Max(c.b,floor),1);
                    }
                    night.Add(s);
                }
                Debug.Log($"Night: {maps.Length} atlases, {night.Count} surfaces.");
                return night;
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(sources);
                main.enabled = bounce.enabled = true;
                window.color = windowColor;
                window.intensity = windowPower;
                lamp.SetColor("_EmissionColor", emission);
                RenderSettings.ambientLight = ambient;
            }
        }

        static Material NightMaterial(NightSurface s)
        {
            var r = s.renderer;
            var src = r.sharedMaterial;
            var key = r.name == "Mesh" && r.GetComponentInParent<MarkerPresentation>() ? "P_Pen" + r.transform.parent.parent.GetSiblingIndex() : r.name;
            string path = $"{NightFolder}/{key}.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(Shader.Find("Langley/NightRoom"));
                AssetDatabase.CreateAsset(mat, path);
            }
            if(DeskSurface(r.name)) SetDeskSurface(mat,r.name,true);
            mat.mainTexture = src.mainTexture;
            mat.mainTextureScale = src.mainTextureScale;
            mat.mainTextureOffset = src.mainTextureOffset;
            mat.color = src.color;
            if(!DeskSurface(r.name)) mat.SetTexture("_NightMap", s.map);
            mat.SetVector("_Probe", s.probe);
            if (s.map)
            {
                var a = r.lightmapScaleOffset;
                var b = s.scaleOffset;
                if (r.lightmapIndex < 0 || a.x <= 0 || a.y <= 0)
                    throw new InvalidOperationException("Missing lit atlas for " + r.name);
                float u = b.x/a.x, v = b.y/a.y;
                mat.SetVector("_NightST", new Vector4(u,v,b.z - a.z*u,b.w - a.w*v));
            }
            if (r.name == "Huntsman" || r.name == "GameSir")
            {
                mat.SetTexture("_EmissionMap", src.GetTexture("_EmissionMap"));
                mat.SetColor("_EmissionColor", src.GetColor("_EmissionColor"));
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        static void BindSwitch(Transform geometry, Transform lights, List<NightSurface> night)
        {
            var plate = FindMesh(geometry,"LightSwitch");
            var button = lights.Find("Ceiling switch");
            if (!button)
            {
                button = new GameObject("Ceiling switch").transform;
                button.SetParent(lights,false);
                button.gameObject.AddComponent<BoxCollider>();
            }
            var hit = plate.bounds;
            hit.Encapsulate(FindMesh(geometry, "SwitchRocker").bounds);
            button.position = hit.center;
            var box = button.GetComponent<BoxCollider>();
            box.size = hit.size + Vector3.forward * .009f; // clearance for the rocking paddle
            EditorUtility.SetDirty(box);
            var control = button.GetComponent<RoomLightSwitch>();
            if (!control) control = button.gameObject.AddUdonSharpComponent<RoomLightSwitch>();
            control.rocker = FindMesh(geometry, "SwitchRocker").transform;
            control.roomProbe = lights.Find("Room Reflection").GetComponent<ReflectionProbe>();
            control.deskProbe = lights.Find("Desk Reflection").GetComponent<ReflectionProbe>();
            control.deskReflection = control.deskProbe.intensity;
            control.litReflection = control.roomProbe.intensity;
            control.surfaces = night.Select(s => s.renderer).ToArray();
            control.lit = night.Select(s => s.renderer.sharedMaterial).ToArray();
            control.dark = night.Select(NightMaterial).ToArray();
            UdonSharpEditorUtility.CopyProxyToUdon(control);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(control);
            backing.interactText = "顶灯";
            backing.proximity = 2f;
            EditorUtility.SetDirty(backing);
            EditorUtility.SetDirty(control);
        }

        public static void VerifyDeskPreview()
        {
            var scene = OpenOrCreateRoom();
            var renderers = ValidateSource(scene);
            var control = scene.GetRootGameObjects().Single(o => o.name == "Baked Lighting")
                .GetComponentInChildren<RoomLightSwitch>();
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(control);
            if (!udon || !udon.GetComponent<BoxCollider>() || !control.rocker || !control.roomProbe ||
                !udon.publicVariables.TryGetVariableValue("surfaces", out Renderer[] surfaces) ||
                !udon.publicVariables.TryGetVariableValue("lit", out Material[] day) ||
                !udon.publicVariables.TryGetVariableValue("dark", out Material[] night) ||
                !surfaces.SequenceEqual(control.surfaces) || !day.SequenceEqual(control.lit) ||
                !night.SequenceEqual(control.dark) || surfaces.Length != renderers.Length - 2)
                throw new InvalidOperationException("Incomplete persisted switch bindings");
            for (int i = 0; i < surfaces.Length; i++)
            {
                if (!surfaces[i] || !night[i] || !day[i] || surfaces[i].sharedMaterial != day[i] ||
                    (night[i].GetVector("_Probe").w == 0 && !night[i].GetTexture("_NightMap")))
                    throw new InvalidOperationException("Missing surface binding " + i);
            }
            CaptureRoom(scene);
            Debug.Log($"Verified {surfaces.Length} Udon renderer bindings and both lighting states.");
        }

        public static void InspectEntry()
        {
            var scene=OpenOrCreateRoom();
            var view=new GameObject("Inspection").AddComponent<Camera>();
            try {
                CompareDeskLighting(view,scene.GetRootGameObjects().Single(g=>g.name=="Room Geometry").transform);
                SaveDuvetSurface(GameObject.Find(DuvetRoot),"quilt-editor");
                CaptureView(view,new Vector3(1.968f,1.69f,1.22f),new Vector3(2.03f,.622f,1.12f),78,"quilt-editor.jpg");
            }
            finally { UnityEngine.Object.DestroyImmediate(view.gameObject); }
        }

        static void CompareDeskLighting(Camera view, Transform geometry)
        {
            var control = geometry.gameObject.scene.GetRootGameObjects().Single(o => o.name == "Baked Lighting")
                .GetComponentInChildren<RoomLightSwitch>();
            if (!control) return;
            void Views(string state)
            {
                CaptureView(view,new Vector3(2.01f,1.19f,3.39f),new Vector3(2.04f,1.16f,3.63f),39,$"switch-{state}.jpg");
                CaptureView(view,new Vector3(1.93f,.35f,3.39f),new Vector3(1.86f,.294f,3.63f),39,$"outlet-{state}.jpg");
                CaptureView(view,new Vector3(2.67f,.94f,.29f),new Vector3(2.74f,.88f,.105f),33,$"duvet-button-{state}.jpg");
                CaptureView(view,new Vector3(1.59f,1.39f,1.29f),new Vector3(1.59f,1.13f,3.64f),60,$"entry-wall-{state}.jpg");
                CaptureView(view,new Vector3(1.96f,1.52f,1.91f),new Vector3(2.60f,1.03f,3.64f),69,$"entry-{state}.jpg");
                CaptureView(view,new Vector3(1.03f,1.17f,2.81f),new Vector3(.856f,.945f,3.64f),35,$"closet-grips-{state}.jpg");
                CaptureView(view,new Vector3(2.14f,.43f,2.85f),new Vector3(2.62f,.115f,3.64f),52,$"threshold-{state}.jpg");
                CaptureView(view,new Vector3(1.44f,1.36f,2.33f),new Vector3(.2f,.64f,2.03f),68f,$"sewing-{state}.jpg");
                CaptureView(view,new Vector3(1.13f,1.44f,2.09f),new Vector3(.2f,.85f,2.08f),60f,$"worktop-{state}.jpg");
                CaptureView(view,new Vector3(1.37f,.63f,2.2f),new Vector3(.23f,.25f,2.12f),52f,$"floor-{state}.jpg");
                CaptureView(view,new Vector3(2.45f,1.52f,2.94f),new Vector3(.74f,.81f,1.16f),68f,$"overview-{state}.jpg");
                CaptureView(view,new Vector3(.37f,1.43f,.74f),new Vector3(.158f,1.24f,.315f),32f,$"tower-{state}.jpg");
                CaptureView(view,new Vector3(1.28f,1.057f,.65f),new Vector3(1.254f,.837f,.24f),37f,$"shelf-{state}.jpg");
                CaptureView(view,new Vector3(.87f,1.38f,1.61f),new Vector3(.733f,.932f,.265f),51f,$"desk-{state}.jpg");
                CaptureView(view,new Vector3(.932f,.943f,1.056f),new Vector3(.807f,.762f,.375f),38f,$"peripherals-{state}.jpg");
                CaptureView(view,new Vector3(2.09f,1.51f,2.62f),new Vector3(.45f,1.09f,.91f),66f,$"room-{state}.jpg");
                CaptureView(view,new Vector3(.435f,1.025f,.887f),new Vector3(.191f,.78f,.542f),39f,$"controller-{state}.jpg");
            }
            Views("on");
            control.Interact();
            try
            {
                for (int i = 0; i < control.surfaces.Length; ++i)
                    if (control.surfaces[i].sharedMaterial != control.dark[i])
                        throw new InvalidOperationException("Switch did not darken " + control.surfaces[i].name);
                Views("off");
            }
            finally { control.Interact(); }
            for (int i = 0; i < control.surfaces.Length; ++i)
                if (control.surfaces[i].sharedMaterial != control.lit[i])
                    throw new InvalidOperationException("Switch did not restore " + control.surfaces[i].name);
        }
    }
}
