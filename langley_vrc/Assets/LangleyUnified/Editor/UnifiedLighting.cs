using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace Langley.Unified.Editor
{
    public static class UnifiedLighting
    {
        private const string BaseDir = "Assets/LangleyUnified";
        private const string NewScenePath = BaseDir + "/Scenes/LangleyRoom_Unified.unity";
        private const string LightingSettingsPath = BaseDir + "/Scenes/Lighting/UnifiedRoomLighting.lighting";
        private const string NightMapAssetPath = BaseDir + "/Scenes/Lighting/NightLightmap-0.exr";

        private static Transform FindInScene(Scene scene, string name)
        {
            return scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == name);
        }

        [MenuItem("Langley/Unified/Bake Day and Night Lighting")]
        public static void Bake()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || Lightmapping.isRunning)
                throw new InvalidOperationException("Stop Play mode and any running bake first.");
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);
            var casement = FindInScene(scene, "Casement");
            bool visible = casement && casement.gameObject.activeSelf;
            try
            {
                BakeLighting(scene, casement, visible);
            }
            finally
            {
                if (casement) casement.gameObject.SetActive(visible);
            }
        }

        private static void BakeLighting(Scene scene, Transform casementT, bool casementWasActive)
        {
            var ls = AssetDatabase.LoadAssetAtPath<LightingSettings>(LightingSettingsPath);
            if (!ls)
            {
                ls = new LightingSettings();
                AssetDatabase.CreateAsset(ls, LightingSettingsPath);
            }
            ls.bakedGI = true;
            ls.realtimeGI = false;
            ls.lightmapper = LightingSettings.Lightmapper.ProgressiveGPU;
            ls.mixedBakeMode = MixedLightingMode.Shadowmask;
            ls.directionalityMode = LightmapsMode.CombinedDirectional;
            ls.maxBounces = 4;
            ls.lightmapResolution = 38f;
            ls.lightmapMaxSize = 1024;
            ls.lightmapPadding = 4;
            ls.ao = true;
            ls.aoMaxDistance = 0.12f;
            ls.aoExponentIndirect = 1.0f;
            ls.aoExponentDirect = 0.25f;
            ls.directSampleCount = 128;
            ls.indirectSampleCount = 256;
            ls.environmentSampleCount = 128;
            ls.filteringMode = LightingSettings.FilterMode.Advanced;
            ls.denoiserTypeDirect = LightingSettings.DenoiserType.None;
            ls.filterTypeDirect = LightingSettings.FilterType.None;
            ls.filteringGaussianRadiusDirect = 0;
            ls.filteringGaussianRadiusAO = 1;
            EditorUtility.SetDirty(ls);
            Lightmapping.lightingSettings = ls;

            var mainL = FindInScene(scene, "Ceiling diffuser")?.GetComponent<Light>();
            var bounceL = FindInScene(scene, "Ceiling bounce")?.GetComponent<Light>();
            var winL = FindInScene(scene, "Window dusk spill")?.GetComponent<Light>();
            bool mainEnabled = mainL && mainL.enabled;
            bool bounceEnabled = bounceL && bounceL.enabled;
            var lampMr = FindInScene(scene, "CeilingLamp")?.GetComponent<MeshRenderer>();
            var lampMat = lampMr ? lampMr.sharedMaterial : null;
            var blindsMrBake = FindInScene(scene, "Blinds")?.GetComponent<MeshRenderer>();

            // Hide Casement during ALL GI bakes so WindowLeaf never blocks Window dusk spill behind Blinds
            if (casementT) casementT.gameObject.SetActive(false);

            Color origAmbient = RenderSettings.ambientLight;
            Color origWinCol = winL ? winL.color : Color.white;
            float origWinInt = winL ? winL.intensity : 0.14f;
            Vector3 origWinPos = winL ? winL.transform.position : Vector3.zero;
            Quaternion origWinRot = winL ? winL.transform.rotation : Quaternion.identity;
            Color origLampEm = lampMat && lampMat.HasProperty("_EmissionColor") ? lampMat.GetColor("_EmissionColor") : Color.white;

            Texture2D nightMapTex = null;
            Texture2D blindsNightTex = null;
            Vector4 blindsNightST = new Vector4(1f, 1f, 0f, 0f);
            var nightTemp = new GameObject("_NightBakeLightsOnly");
            try
            {
                if (mainL) mainL.enabled = false;
                if (bounceL) bounceL.enabled = false;
                if (lampMat && lampMat.HasProperty("_EmissionColor")) lampMat.SetColor("_EmissionColor", Color.black);
                // Calibrated to IMG_8191 / IMG_8195: deep cool shadow away from window + warm streetlight spill + PC orange & blue-white LEDs
                RenderSettings.ambientLight = new Color(0.013f, 0.014f, 0.018f);
                if (winL) { winL.color = new Color(1f, 0.94f, 0.80f); winL.intensity = 0.48f; }

                void AddPt(string n, Vector3 p, Color c, float i, float range)
                {
                    var g = new GameObject(n); g.transform.SetParent(nightTemp.transform, false); g.transform.position = p;
                    var l = g.AddComponent<Light>(); l.type = LightType.Point; l.lightmapBakeType = LightmapBakeType.Baked;
                    l.color = c; l.intensity = i; l.range = range;
                }

                AddPt("Case_Night", new Vector3(0.207f, 1.217f, 0.042f), new Color(1f, 0.28f, 0.06f), 0.09f, 0.42f);
                AddPt("Kbd_Night", new Vector3(0.94f, 0.77f, 0.465f), Color.white, 0.008f, 0.22f);
                AddPt("Dell_Eth_Night", new Vector3(0.055f, 0.14f, 1.82f), new Color(0.22f, 1.0f, 0.32f), 0.045f, 0.32f);
                AddPt("Router_Green_Night", new Vector3(0.32f, 0.06f, 0.917f), new Color(0.15f, 1.0f, 0.28f), 0.045f, 0.28f);

                if (blindsMrBake) { blindsMrBake.receiveGI = ReceiveGI.LightProbes; blindsMrBake.scaleInLightmap = 0f; }

                bool nightRoomOk = Lightmapping.Bake();
                if (nightRoomOk && LightmapSettings.lightmaps != null && LightmapSettings.lightmaps.Length > 0 && LightmapSettings.lightmaps[0].lightmapColor)
                {
                    string src = AssetDatabase.GetAssetPath(LightmapSettings.lightmaps[0].lightmapColor);
                    if (File.Exists(NightMapAssetPath)) { File.Copy(src, NightMapAssetPath, true); AssetDatabase.ImportAsset(NightMapAssetPath, ImportAssetOptions.ForceUpdate); }
                    else AssetDatabase.CopyAsset(src, NightMapAssetPath);
                    nightMapTex = AssetDatabase.LoadAssetAtPath<Texture2D>(NightMapAssetPath);
                    Debug.Log($"[LangleyUnified] NIGHT_PASS1A_ROOM_DONE ok={nightRoomOk} maps={LightmapSettings.lightmaps.Length}");
                }

                if (blindsMrBake)
                {
                    var savedScales = new List<(MeshRenderer mr, ReceiveGI rgi, float sc)>();
                    foreach (var mr in Object.FindObjectsOfType<MeshRenderer>(true))
                    {
                        if (mr == blindsMrBake) continue;
                        if ((GameObjectUtility.GetStaticEditorFlags(mr.gameObject) & StaticEditorFlags.ContributeGI) != 0 && mr.receiveGI == ReceiveGI.Lightmaps)
                        {
                            savedScales.Add((mr, mr.receiveGI, mr.scaleInLightmap));
                            mr.receiveGI = ReceiveGI.LightProbes;
                            mr.scaleInLightmap = 0f;
                        }
                    }
                    bool origAo = ls.ao;
                    ls.ao = false; // Crisp shadow contrast between top lit slat edge and dark underside!
                    blindsMrBake.receiveGI = ReceiveGI.Lightmaps;
                    blindsMrBake.scaleInLightmap = 6.0f;
                    // Outdoor streetlight shining from outside (-X, slightly low) through slats like IMG_8194
                    if (winL)
                    {
                        winL.color = new Color(1f, 0.95f, 0.82f);
                        winL.intensity = 1.95f;
                        winL.transform.position = new Vector3(-0.32f, 1.28f, 1.88f);
                        winL.transform.rotation = Quaternion.Euler(-12f, 90f, 0f);
                    }
                    try
                    {
                        bool nightBlindsOk = Lightmapping.Bake();
                        if (nightBlindsOk && blindsMrBake.lightmapIndex >= 0 && LightmapSettings.lightmaps != null && blindsMrBake.lightmapIndex < LightmapSettings.lightmaps.Length)
                        {
                            var bLmc = LightmapSettings.lightmaps[blindsMrBake.lightmapIndex].lightmapColor;
                            if (bLmc)
                            {
                                string src = AssetDatabase.GetAssetPath(bLmc);
                                string bDst = $"{BaseDir}/Scenes/Lighting/NightLightmap-Blinds.exr";
                                if (File.Exists(bDst)) { File.Copy(src, bDst, true); AssetDatabase.ImportAsset(bDst, ImportAssetOptions.ForceUpdate); }
                                else AssetDatabase.CopyAsset(src, bDst);
                                blindsNightTex = AssetDatabase.LoadAssetAtPath<Texture2D>(bDst);
                                blindsNightST = blindsMrBake.lightmapScaleOffset;
                                Debug.Log($"[LangleyUnified] NIGHT_PASS1B_BLINDS_DONE ok={nightBlindsOk} idx={blindsMrBake.lightmapIndex} st={blindsNightST:F4}");
                            }
                        }
                    }
                    finally
                    {
                        ls.ao = origAo;
                        blindsMrBake.receiveGI = ReceiveGI.LightProbes;
                        blindsMrBake.scaleInLightmap = 0f;
                        foreach (var s in savedScales)
                        {
                            s.mr.receiveGI = s.rgi;
                            s.mr.scaleInLightmap = s.sc;
                        }
                    }
                }
            }
            finally
            {
                Object.DestroyImmediate(nightTemp);
                if (mainL) mainL.enabled = mainEnabled;
                if (bounceL) bounceL.enabled = bounceEnabled;
                if (winL) { winL.color = origWinCol; winL.intensity = origWinInt; winL.transform.SetPositionAndRotation(origWinPos, origWinRot); }
                if (lampMat && lampMat.HasProperty("_EmissionColor")) lampMat.SetColor("_EmissionColor", origLampEm);
                RenderSettings.ambientLight = origAmbient;
            }

            bool ok = Lightmapping.Bake();
            if (casementT) casementT.gameObject.SetActive(casementWasActive);
            if (!ok || !nightMapTex || (blindsMrBake && !blindsNightTex))
                throw new InvalidOperationException("Day or night lightmaps missing. Check the bake log.");
            int lmCount = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;

            var bNightMatAsset = AssetDatabase.LoadAssetAtPath<Material>($"{BaseDir}/Items/06_Window_And_Blinds/Art/Blinds_UnifiedNight.mat");
            if (bNightMatAsset && blindsNightTex)
            {
                bNightMatAsset.SetTexture("_NightMap", blindsNightTex);
                bNightMatAsset.SetVector("_NightST", blindsNightST);
                bNightMatAsset.SetVector("_Probe", Vector4.zero);
                EditorUtility.SetDirty(bNightMatAsset);
            }
            var bMoveMatAsset = AssetDatabase.LoadAssetAtPath<Material>($"{BaseDir}/Items/06_Window_And_Blinds/Art/Blinds_UnifiedMoving.mat");
            if (bMoveMatAsset && blindsNightTex)
            {
                bMoveMatAsset.SetTexture("_NightMap", blindsNightTex);
                bMoveMatAsset.SetVector("_NightST", blindsNightST);
                EditorUtility.SetDirty(bMoveMatAsset);
            }

            int nightMatCount = 0;
            int dynNightMatCount = 0;
            var staticMats = new HashSet<Material>();
            var dynMats = new HashSet<Material>();
            foreach (var r in Object.FindObjectsOfType<MeshRenderer>(true))
            {
                bool isLm = (GameObjectUtility.GetStaticEditorFlags(r.gameObject) & StaticEditorFlags.ContributeGI) != 0 && r.lightmapIndex >= 0 && r.receiveGI == ReceiveGI.Lightmaps;
                foreach (var m in r.sharedMaterials)
                {
                    if (!m || !m.shader || m.shader.name != "Langley/Unified") continue;
                    if (isLm) staticMats.Add(m);
                    else dynMats.Add(m);
                }
            }

            if (nightMapTex)
            {
                foreach (var m in staticMats)
                {
                    m.EnableKeyword("_USE_NIGHT_LIGHTMAP");
                    m.SetFloat("_UseNightLightmap", 1f);
                    m.SetTexture("_NightMap", nightMapTex);
                    m.SetVector("_NightST", new Vector4(1f, 1f, 0f, 0f));
                    m.SetVector("_NightProbe", new Vector4(0.015f, 0.015f, 0.018f, 0f));
                    EditorUtility.SetDirty(m);
                    nightMatCount++;
                }
            }
            foreach (var m in dynMats)
            {
                if (staticMats.Contains(m)) continue;
                m.SetFloat("_NightDim", 0.018f);
                EditorUtility.SetDirty(m);
                dynNightMatCount++;
            }
            Debug.Log($"[LangleyUnified] NIGHT_MATS_BOUND static={nightMatCount} dyn={dynNightMatCount}");

            var probes = Object.FindObjectsOfType<ReflectionProbe>(true);
            var probeStats = probes.Select(p => $"{p.name}(mode={p.mode},baked={(p.bakedTexture != null)})").ToArray();
            Debug.Log($"[LangleyUnified] DAY_BAKE_DONE ok={ok} lightmaps={lmCount} nightMats={nightMatCount} probes=[{string.Join(", ", probeStats)}]");

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save baked scene " + NewScenePath);
            AssetDatabase.SaveAssets();
        }
    }
}
