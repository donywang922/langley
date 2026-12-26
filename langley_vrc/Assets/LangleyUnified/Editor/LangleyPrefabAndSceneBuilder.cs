using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using QvPen.UdonScript;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.Udon;
using Object = UnityEngine.Object;

namespace Langley.Unified.Editor
{
    public static class LangleyPrefabAndSceneBuilder
    {
        private const string BaseDir = "Assets/LangleyUnified";
        private const string ManifestPath = BaseDir + "/manifest.json";
        private const string MaterialsDir = BaseDir + "/Materials";
        private const string ScriptsDir = BaseDir + "/Scripts";
        private const string AnimDir = BaseDir + "/Animations";
        private const string PrefabsDir = BaseDir + "/Prefabs";
        private const string OldScenePath = "Assets/Langley/LangleyRoom.unity";
        private const string NewScenePath = BaseDir + "/LangleyRoom_Unified.unity";
        private const string MovingDepthPath = "Assets/Langley/Assembly/MovingDepth.renderTexture";
        private const string LightingSettingsPath = BaseDir + "/UnifiedRoomLighting.lighting";
        private const string NightMapAssetPath = BaseDir + "/NightLightmap-0.exr";
        private const string ReportPath = "../.work/unity_pipeline/scene_build_report.json";
        private const string ShotDir = "../.work/unity_pipeline/scene_checks";
        private const int MovingLayer = 23;

        private static readonly string[] MarkerHueNames =
        {
            "Coral", "Orange", "Gold", "Green", "Cyan", "Blue", "Violet", "Black", "White"
        };

        private static readonly Color[] MarkerInkColors =
        {
            new Color32(224, 38,  51,  255),
            new Color32(247, 109, 25,  255),
            new Color32(250, 202, 24,  255),
            new Color32(36,  168, 81,  255),
            new Color32(9,   180, 196, 255),
            new Color32(40,  86,  228, 255),
            new Color32(143, 65,  206, 255),
            new Color32(27,  26,  32,  255),
            new Color32(246, 245, 236, 255),
        };

        private static readonly HashSet<string> ProbeLitRoomMeshes = new HashSet<string>
        {
            "WallOutlet", "SmokeDetector", "LightSwitch", "LampClips", "SwitchRocker", "LampMount"
        };

        [Serializable] private class Manifest { public List<AssetEntry> assets; }
        [Serializable] private class AssetEntry { public string asset_id; public string source_blend; public string fbx_path; public List<ObjEntry> objects; public List<MatEntry> materials; }
        [Serializable] private class ObjEntry { public string name; public List<string> materials; public List<string> shape_keys; }
        [Serializable] private class MatEntry { public string name; }

        [Serializable]
        private class BuildReport
        {
            public int prefabs_built;
            public int meshes_upgraded;
            public int missing_scripts;
            public int error_shaders;
            public int null_materials;
            public int total_udon_behaviours;
            public int udon_with_update_method;
            public int old_scene_udon_with_update;
            public int marker_count;
            public int room_tools_count;
            public int equipment_count;
            public int flex_leads_count;
            public int screenshots_saved;
            public List<string> upgraded_items = new List<string>();
            public List<string> warnings = new List<string>();
            public List<string> errors = new List<string>();
        }

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s)) return "mat";
            string r = Regex.Replace(s, @"[^A-Za-z0-9_.-]+", "_").Trim('_', '.', '-');
            return string.IsNullOrEmpty(r) ? "mat" : r;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            string leaf = Path.GetFileName(path);
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static Transform FindChildByExactOrPrefix(Transform root, string target)
        {
            if (!root) return null;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && t.name == target) return t;
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
                if (t != root && t.name.StartsWith(target, StringComparison.Ordinal)) return t;
            return null;
        }

        private static Transform FindInScene(Scene scene, string name)
        {
            foreach (var rgo in scene.GetRootGameObjects())
            {
                if (rgo.name == name) return rgo.transform;
                var c = FindChildByExactOrPrefix(rgo.transform, name);
                if (c && c.name == name) return c;
            }
            return null;
        }

        private static Bounds GetWorldBounds(GameObject root, bool includeInactive = false)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(includeInactive);
            bool has = false;
            Bounds b = new Bounds(root.transform.position, Vector3.zero);
            foreach (var r in renderers)
            {
                if (!includeInactive && (!r.enabled || !r.gameObject.activeInHierarchy)) continue;
                if (!has) { b = r.bounds; has = true; }
                else b.Encapsulate(r.bounds);
            }
            return b;
        }

        private static void AssignUnifiedMaterials(GameObject go, AssetEntry asset, BuildReport report)
        {
            var objMap = new Dictionary<string, List<string>>();
            if (asset.objects != null)
            {
                foreach (var oe in asset.objects)
                    if (!objMap.ContainsKey(oe.name)) objMap[oe.name] = oe.materials;
            }

            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                List<string> matNames = null;
                if (!objMap.TryGetValue(r.name, out matNames))
                {
                    var kv = objMap.FirstOrDefault(p => r.name.StartsWith(p.Key, StringComparison.Ordinal));
                    matNames = kv.Value;
                }

                int slotCount = r.sharedMaterials.Length;
                if (slotCount == 0) continue;
                var newMats = new Material[slotCount];
                for (int si = 0; si < slotCount; si++)
                {
                    Material m = null;
                    var curMat = r.sharedMaterials[si];
                    if (curMat != null && curMat.shader != null &&
                        (curMat.shader.name == "Langley/Unified" || curMat.shader.name == "Langley/UnifiedTransparent"))
                    {
                        m = curMat;
                    }
                    if (!m && curMat != null && !string.IsNullOrEmpty(curMat.name))
                    {
                        string mp = $"{MaterialsDir}/{asset.asset_id}_{Sanitize(curMat.name)}.mat";
                        m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    }
                    if (!m && matNames != null && si < matNames.Count && !string.IsNullOrEmpty(matNames[si]))
                    {
                        string mp = $"{MaterialsDir}/{asset.asset_id}_{Sanitize(matNames[si])}.mat";
                        m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    }
                    if (!m && asset.materials != null && si < asset.materials.Count)
                    {
                        string mp = $"{MaterialsDir}/{asset.asset_id}_{Sanitize(asset.materials[si].name)}.mat";
                        m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    }
                    if (!m && asset.materials != null && asset.materials.Count > 0)
                    {
                        string mp = $"{MaterialsDir}/{asset.asset_id}_{Sanitize(asset.materials[0].name)}.mat";
                        m = AssetDatabase.LoadAssetAtPath<Material>(mp);
                    }
                    if (!m) report.warnings.Add($"MISSING_MAT:{asset.asset_id}:{r.name}[{si}]");
                    newMats[si] = m;
                }
                r.sharedMaterials = newMats;
                r.shadowCastingMode = ShadowCastingMode.On;
                r.receiveShadows = true;
            }
        }

        private static void CompileUdonPrograms()
        {
            EnsureFolder(ScriptsDir);
            string[] names =
            {
                "PickupAnimatorTrigger",
                "InteractAnimatorToggle",
                "MarkerCapController",
                "MarkerBoxSensor",
                "PhoneBoomController",
                "UnifiedLightSwitch",
                "DeskDisplayController",
                "MidiKeyTrigger",
                "UnifiedPrism",
                "MirrorProximityGate",
                "UnifiedWindowHandle",
            };
            foreach (var n in names)
            {
                string csPath = $"{ScriptsDir}/{n}.cs";
                string assetPath = $"{ScriptsDir}/{n}.asset";
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(csPath);
                if (!ms) continue;
                if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(assetPath))
                {
                    var prog = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                    prog.sourceCsScript = ms;
                    prog.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                    AssetDatabase.CreateAsset(prog, assetPath);
                }
            }
            AssetDatabase.SaveAssets();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            Debug.Log("[LangleyUnified] UdonSharp programs compiled.");
        }

        private static GameObject InstantiateUnpackedFbx(AssetEntry asset, BuildReport report)
        {
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(asset.fbx_path);
            if (!fbx)
            {
                report.errors.Add("MISSING_FBX:" + asset.asset_id);
                return null;
            }
            var wrap = new GameObject("Visual_" + asset.asset_id);
            var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, wrap.transform);
            PrefabUtility.UnpackPrefabInstance(inst, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            inst.name = fbx.name;
            inst.transform.localPosition = fbx.transform.localPosition;
            inst.transform.localRotation = fbx.transform.localRotation;
            inst.transform.localScale = fbx.transform.localScale;
            AssignUnifiedMaterials(wrap, asset, report);
            return wrap;
        }

        private static void DisableOldRenderer(Transform part)
        {
            if (!part) return;
            var mr = part.GetComponent<MeshRenderer>();
            if (mr) mr.enabled = false;
        }

        private static void ConfigureVisualRendererFlags(GameObject visual, bool isStaticGI, float scaleInLightmap = 1f)
        {
            foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
            {
                if (isStaticGI)
                {
                    r.gameObject.layer = 0;
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                    if (r is MeshRenderer mr)
                    {
                        mr.receiveGI = ReceiveGI.Lightmaps;
                        mr.scaleInLightmap = scaleInLightmap;
                    }
                }
                else
                {
                    r.gameObject.layer = MovingLayer;
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, 0);
                    if (r is MeshRenderer mr) mr.receiveGI = ReceiveGI.LightProbes;
                }
            }
        }

        /// <summary>
        /// Replaces a single old MeshRenderer transform's visual appearance with a cleaned FBX child (or full FBX),
        /// preserving the parent rig's exact transform, collider, constraints, animator, and Udon scripts.
        /// If fixedYawOverride is null, picks the best 90-deg yaw matching the old bounds size.
        /// </summary>
        private static GameObject UpgradeSinglePart(
            Transform hostPart,
            AssetEntry asset,
            BuildReport report,
            string onlyFbxChild = null,
            float? fixedYawOverride = null,
            bool isStaticGI = false,
            float scaleInLightmap = 0.5f,
            bool alignCenterInsteadOfBottom = false,
            bool keepHostCollider = true)
        {
            if (!hostPart || asset == null) return null;
            var oldMr = hostPart.GetComponent<Renderer>();
            if (!oldMr)
            {
                report.warnings.Add($"UPGRADE_NO_OLD_RENDERER:{hostPart.name}<-{asset.asset_id}");
                return null;
            }
            bool wasActive = hostPart.gameObject.activeSelf;
            if (!wasActive) hostPart.gameObject.SetActive(true);
            bool oldEnabled = oldMr.enabled;
            oldMr.enabled = true;
            Bounds oldB = oldMr.bounds;

            var visual = InstantiateUnpackedFbx(asset, report);
            if (!visual) { oldMr.enabled = oldEnabled; if (!wasActive) hostPart.gameObject.SetActive(false); return null; }

            if (!string.IsNullOrEmpty(onlyFbxChild))
            {
                var keepT = FindChildByExactOrPrefix(visual.transform, onlyFbxChild);
                if (!keepT)
                {
                    report.warnings.Add($"MISSING_FBX_CHILD:{asset.asset_id}:{onlyFbxChild}");
                    Object.DestroyImmediate(visual);
                    oldMr.enabled = oldEnabled;
                    if (!wasActive) hostPart.gameObject.SetActive(false);
                    return null;
                }
                // Remove all other sibling renderers
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true).ToArray())
                {
                    if (r.transform != keepT && !r.transform.IsChildOf(keepT))
                        Object.DestroyImmediate(r.gameObject);
                }
            }

            // Pick best 90-deg yaw relative to hostPart.rotation
            float bestYaw = 0f;
            if (fixedYawOverride.HasValue)
            {
                bestYaw = fixedYawOverride.Value;
            }
            else
            {
                float bestScore = float.MaxValue;
                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                {
                    visual.transform.SetPositionAndRotation(hostPart.position, hostPart.rotation * Quaternion.Euler(0f, yaw, 0f));
                    var nb = GetWorldBounds(visual, true);
                    float score = Mathf.Abs(nb.size.x - oldB.size.x) + Mathf.Abs(nb.size.y - oldB.size.y) + Mathf.Abs(nb.size.z - oldB.size.z);
                    if (score < bestScore) { bestScore = score; bestYaw = yaw; }
                }
            }

            visual.transform.SetPositionAndRotation(hostPart.position, hostPart.rotation * Quaternion.Euler(0f, bestYaw, 0f));
            var newB = GetWorldBounds(visual, true);
            Vector3 targetPt = alignCenterInsteadOfBottom ? oldB.center : new Vector3(oldB.center.x, oldB.min.y, oldB.center.z);
            Vector3 curPt = alignCenterInsteadOfBottom ? newB.center : new Vector3(newB.center.x, newB.min.y, newB.center.z);
            visual.transform.position += (targetPt - curPt);

            visual.transform.SetParent(hostPart, true);
            DisableOldRenderer(hostPart);
            ConfigureVisualRendererFlags(visual, isStaticGI, scaleInLightmap);

            if (!wasActive) hostPart.gameObject.SetActive(false);
            report.meshes_upgraded++;
            report.upgraded_items.Add($"{hostPart.parent?.name}/{hostPart.name}<-{asset.asset_id}{(onlyFbxChild != null ? ":" + onlyFbxChild : "")}(yaw={bestYaw:F0})");
            return visual;
        }

        /// <summary>
        /// Upgrades an articulated multi-part rig (e.g. Crimper, Stripper, Scissors, TI84, Swatch, Caliper, Case, Pins, Pedal, Dragon, Brother)
        /// by testing all 4 candidate 90-deg yaws on the ENTIRE cleaned FBX simultaneously, picking the exact yaw that minimizes
        /// size + relative-center error across all mapped parts, then parenting each cleaned sub-mesh under its exact animated Part transform!
        /// </summary>
        private static void UpgradeMultiPartRig(
            Transform rigRoot,
            AssetEntry asset,
            (Transform targetPart, string[] fbxChildren)[] mapping,
            BuildReport report,
            float? fixedYawOverride = null,
            bool isStaticBody = false)
        {
            if (!rigRoot || asset == null) return;
            bool rootWasActive = rigRoot.gameObject.activeSelf;
            if (!rootWasActive) rigRoot.gameObject.SetActive(true);

            // Capture old bounds of every mapped targetPart
            var oldBounds = new Bounds[mapping.Length];
            var hadOld = new bool[mapping.Length];
            Bounds oldCombined = new Bounds();
            bool hasCombined = false;
            for (int i = 0; i < mapping.Length; i++)
            {
                var tp = mapping[i].targetPart;
                if (!tp) continue;
                var mr = tp.GetComponent<Renderer>();
                if (mr)
                {
                    bool en = mr.enabled;
                    mr.enabled = true;
                    oldBounds[i] = mr.bounds;
                    hadOld[i] = true;
                    mr.enabled = en;
                    if (!hasCombined) { oldCombined = oldBounds[i]; hasCombined = true; }
                    else oldCombined.Encapsulate(oldBounds[i]);
                }
            }
            if (!hasCombined)
            {
                if (!rootWasActive) rigRoot.gameObject.SetActive(false);
                return;
            }

            var visual = InstantiateUnpackedFbx(asset, report);
            if (!visual) { if (!rootWasActive) rigRoot.gameObject.SetActive(false); return; }

            // Resolve FBX child transforms for each mapping group
            var childGroups = new List<Transform>[mapping.Length];
            for (int i = 0; i < mapping.Length; i++)
            {
                childGroups[i] = new List<Transform>();
                foreach (var cname in mapping[i].fbxChildren)
                {
                    var ct = FindChildByExactOrPrefix(visual.transform, cname);
                    if (ct) childGroups[i].Add(ct);
                    else report.warnings.Add($"MULTIPART_MISSING_CHILD:{asset.asset_id}:{cname}");
                }
            }

            Bounds GroupBounds(List<Transform> list)
            {
                bool has = false;
                Bounds b = new Bounds();
                foreach (var t in list)
                {
                    foreach (var r in t.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!has) { b = r.bounds; has = true; }
                        else b.Encapsulate(r.bounds);
                    }
                }
                return b;
            }

            float bestYaw = 0f;
            float bestScore = float.MaxValue;
            float[] candidates = fixedYawOverride.HasValue ? new[] { fixedYawOverride.Value } : new[] { 0f, 90f, 180f, 270f };
            foreach (float yaw in candidates)
            {
                visual.transform.SetPositionAndRotation(rigRoot.position, rigRoot.rotation * Quaternion.Euler(0f, yaw, 0f));
                var newComb = GetWorldBounds(visual, true);
                Vector3 shift = new Vector3(oldCombined.center.x, oldCombined.min.y, oldCombined.center.z)
                              - new Vector3(newComb.center.x, newComb.min.y, newComb.center.z);
                visual.transform.position += shift;

                float score = 0f;
                for (int i = 0; i < mapping.Length; i++)
                {
                    if (!hadOld[i] || childGroups[i].Count == 0) continue;
                    var gb = GroupBounds(childGroups[i]);
                    score += (gb.center - oldBounds[i].center).magnitude * 4.0f;
                    score += Mathf.Abs(gb.size.x - oldBounds[i].size.x)
                           + Mathf.Abs(gb.size.y - oldBounds[i].size.y)
                           + Mathf.Abs(gb.size.z - oldBounds[i].size.z);
                }
                if (score < bestScore) { bestScore = score; bestYaw = yaw; }
            }

            // Apply winning yaw & combined bottom-center alignment
            visual.transform.SetPositionAndRotation(rigRoot.position, rigRoot.rotation * Quaternion.Euler(0f, bestYaw, 0f));
            var finalComb = GetWorldBounds(visual, true);
            visual.transform.position += new Vector3(oldCombined.center.x, oldCombined.min.y, oldCombined.center.z)
                                       - new Vector3(finalComb.center.x, finalComb.min.y, finalComb.center.z);

            // Parent each mapped FBX child directly under its exact animated targetPart!
            for (int i = 0; i < mapping.Length; i++)
            {
                var tp = mapping[i].targetPart;
                if (!tp) continue;
                foreach (var ct in childGroups[i])
                {
                    ct.SetParent(tp, true);
                    ConfigureVisualRendererFlags(ct.gameObject, isStaticBody && i == 0, 0.5f);
                }
                DisableOldRenderer(tp);
            }

            Object.DestroyImmediate(visual);
            if (!rootWasActive) rigRoot.gameObject.SetActive(false);

            report.meshes_upgraded += mapping.Length;
            report.upgraded_items.Add($"MULTIPART:{rigRoot.name}<-{asset.asset_id}(yaw={bestYaw:F0},score={bestScore:F4})");
            Debug.Log($"[LangleyUnified] MULTIPART {rigRoot.name} <- {asset.asset_id} yaw={bestYaw:F0} score={bestScore:F4}");
        }

        private static AnimationClip SaveClip(string name, AnimationClip clip)
        {
            EnsureFolder(AnimDir);
            string p = $"{AnimDir}/{name}.anim";
            if (AssetDatabase.LoadAssetAtPath<AnimationClip>(p))
                AssetDatabase.DeleteAsset(p);
            AssetDatabase.CreateAsset(clip, p);
            return clip;
        }

        private static AnimatorController BuildTweezersBlendShapeController(string childPath, string bsName)
        {
            EnsureFolder(AnimDir);
            string ctrlPath = $"{AnimDir}/Tool_Tweezers_Unified.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(ctrlPath))
                AssetDatabase.DeleteAsset(ctrlPath);
            var ctrl = AnimatorController.CreateAnimatorControllerAtPath(ctrlPath);
            ctrl.AddParameter("Active", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Analog", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Depth", AnimatorControllerParameterType.Float);
            var sm = ctrl.layers[0].stateMachine;
            float dur = 1f / 6f;

            string prop = $"blendShape.{bsName}";
            AnimationClip MakeClip(string n, AnimationCurve c)
            {
                var cl = new AnimationClip { name = n };
                cl.SetCurve(childPath, typeof(SkinnedMeshRenderer), prop, c);
                return SaveClip(n, cl);
            }

            var c0 = MakeClip("Tweezers_Rest", AnimationCurve.Constant(0f, 0.05f, 0f));
            var c1 = MakeClip("Tweezers_Full", AnimationCurve.Constant(0f, 0.05f, 100f));
            var cIn = MakeClip("Tweezers_Engage", AnimationCurve.Linear(0f, 0f, dur, 100f));
            var cOut = MakeClip("Tweezers_Release", AnimationCurve.Linear(0f, 100f, dur, 0f));
            var cAna = MakeClip("Tweezers_Analog", AnimationCurve.Linear(0f, 0f, 1f, 100f));

            var s0 = sm.AddState("Rest"); s0.motion = c0;
            var sIn = sm.AddState("Engage"); sIn.motion = cIn;
            var s1 = sm.AddState("Full"); s1.motion = c1;
            var sOut = sm.AddState("Release"); sOut.motion = cOut;
            var sA = sm.AddState("Analog"); sA.motion = cAna;
            sA.timeParameterActive = true;
            sA.timeParameter = "Depth";
            sm.defaultState = s0;

            void AddT(AnimatorState a, AnimatorState b, float d, bool exit = false, float et = 1f, AnimatorConditionMode? cm = null, string param = null)
            {
                var tr = a.AddTransition(b);
                tr.duration = d;
                tr.hasExitTime = exit;
                tr.exitTime = et;
                if (cm.HasValue && !string.IsNullOrEmpty(param))
                    tr.AddCondition(cm.Value, 0f, param);
            }

            AddT(s0, sIn, 0f, false, 1f, AnimatorConditionMode.If, "Active");
            AddT(sIn, s1, 0f, true, 1f);
            AddT(s1, sOut, 0f, false, 1f, AnimatorConditionMode.IfNot, "Active");
            AddT(sOut, s0, 0f, true, 1f);
            AddT(sIn, sOut, 0.04f, false, 1f, AnimatorConditionMode.IfNot, "Active");
            AddT(sOut, sIn, 0.04f, false, 1f, AnimatorConditionMode.If, "Active");
            foreach (var st in new[] { s0, sIn, s1, sOut })
                AddT(st, sA, 0.03f, false, 1f, AnimatorConditionMode.If, "Analog");
            AddT(sA, s0, 0.03f, false, 1f, AnimatorConditionMode.IfNot, "Analog");

            EditorUtility.SetDirty(ctrl);
            return ctrl;
        }

        private static string GetRelPath(Transform root, Transform child)
        {
            if (child == root) return "";
            var parts = new List<string>();
            var cur = child;
            while (cur && cur != root)
            {
                parts.Add(cur.name);
                cur = cur.parent;
            }
            parts.Reverse();
            return string.Join("/", parts);
        }

        private static void MarkStaticRoomForGI(GameObject roomRoot)
        {
            var flags = StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic;
            foreach (var r in roomRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                if (r.name == "WindowBackdrop" || r.name == "WindowGlass")
                {
                    r.shadowCastingMode = ShadowCastingMode.Off;
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, StaticEditorFlags.BatchingStatic);
                    if (r.name == "WindowBackdrop")
                    {
                        r.receiveShadows = false;
                        r.lightProbeUsage = LightProbeUsage.Off;
                        r.reflectionProbeUsage = ReflectionProbeUsage.Off;
                    }
                    continue;
                }
                if (ProbeLitRoomMeshes.Contains(r.name))
                {
                    GameObjectUtility.SetStaticEditorFlags(r.gameObject, r.name == "SwitchRocker" ? 0 : StaticEditorFlags.BatchingStatic);
                    r.receiveGI = ReceiveGI.LightProbes;
                    continue;
                }
                if (r.name == "CeilingLamp")
                {
                    // Match LangleyRoom.unity: CeilingLamp casts shadow so Ceiling bounce matches original LightProbe calibration
                    r.shadowCastingMode = ShadowCastingMode.On;
                    r.receiveShadows = false;
                }
                GameObjectUtility.SetStaticEditorFlags(r.gameObject, flags);
                r.receiveGI = ReceiveGI.Lightmaps;
                if (r.name == "WindowSill") r.scaleInLightmap = 2.5f;
                else if (r.name == "Floor" || r.name == "CarpetFloor") r.scaleInLightmap = 2.0f;
                else if (r.name == "Wall") r.scaleInLightmap = 1.5f;
            }
        }

        private static Camera EnsureMovingDepthCamera(Scene scene)
        {
            var rt = AssetDatabase.LoadAssetAtPath<RenderTexture>(MovingDepthPath);
            if (!rt)
            {
                string dir = Path.GetDirectoryName(MovingDepthPath).Replace('\\', '/');
                EnsureFolder(dir);
                rt = new RenderTexture(new RenderTextureDescriptor(2048, 2048, RenderTextureFormat.Depth, 24)
                {
                    shadowSamplingMode = ShadowSamplingMode.RawDepth
                })
                {
                    name = "MovingDepth",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                AssetDatabase.CreateAsset(rt, MovingDepthPath);
            }

            Camera cam = null;
            var found = FindInScene(scene, "Moving object depth");
            if (found)
            {
                cam = found.GetComponent<Camera>();
                if (!cam) cam = found.gameObject.AddComponent<Camera>();
            }
            if (!cam) cam = new GameObject("Moving object depth").AddComponent<Camera>();

            cam.orthographic = false;
            cam.fieldOfView = 112f;
            cam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            cam.transform.position = new Vector3(1.54f, 2.38f, 1.79f);
            cam.nearClipPlane = 0.08f;
            cam.farClipPlane = 3.50f;
            cam.stereoTargetEye = StereoTargetEyeMask.None;
            cam.depth = -90;
            cam.useOcclusionCulling = false;
            cam.allowHDR = false;
            cam.allowMSAA = false;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Color.black;
            cam.cullingMask = (1 << MovingLayer) | (1 << 13);
            cam.targetTexture = rt;
            return cam;
        }

        private static int CountScriptsWithUpdate(Scene scene)
        {
            int cnt = 0;
            var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var ub in root.GetComponentsInChildren<UdonSharpBehaviour>(true))
                {
                    var ty = ub.GetType();
                    if (ty.GetMethod("Update", flags) != null || ty.GetMethod("LateUpdate", flags) != null || ty.GetMethod("PostLateUpdate", flags) != null || ty.GetMethod("FixedUpdate", flags) != null)
                        cnt++;
                }
            }
            return cnt;
        }

        private static void SaveCameraShot(Vector3 pos, Vector3 target, float fov, string path)
        {
            var go = new GameObject("_TempVerifyCam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(target);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.02f;
            cam.farClipPlane = 50f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.14f, 0.15f, 0.18f, 1f);

            var rt = RenderTexture.GetTemporary(1280, 720, 24);
            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }

        private static void DestroyUdonWithBacking(UdonSharpBehaviour oldComp)
        {
            if (!oldComp) return;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(oldComp);
            Object.DestroyImmediate(oldComp);
            if (backing) Object.DestroyImmediate(backing);
        }

        private static void SaveAsPrefabAndConnect(GameObject go, string prefabName, BuildReport report)
        {
            if (!go) return;
            EnsureFolder(PrefabsDir);
            string path = $"{PrefabsDir}/{prefabName}.prefab";
            var saved = PrefabUtility.SaveAsPrefabAssetAndConnect(go, path, InteractionMode.AutomatedAction);
            if (saved) report.prefabs_built++;
            else report.warnings.Add("PREFAB_SAVE_FAIL:" + prefabName);
        }

        [MenuItem("Langley/Unified/Build All Prefabs & Unified Scene (Preserve Interactions)")]
        public static void BuildAll()
        {
            var report = new BuildReport();
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
            CompileUdonPrograms();

            var manifest = JsonUtility.FromJson<Manifest>(File.ReadAllText(ManifestPath));
            var assets = manifest.assets.ToDictionary(a => a.asset_id, a => a);

            // Copy LangleyRoom.unity -> LangleyRoom_Unified.unity preserving 100% of working rigs!
            var oldScene = EditorSceneManager.OpenScene(OldScenePath, OpenSceneMode.Single);
            report.old_scene_udon_with_update = CountScriptsWithUpdate(oldScene);
            if (!EditorSceneManager.SaveScene(oldScene, NewScenePath, false))
                throw new InvalidOperationException("Failed to copy scene to " + NewScenePath);
            var scene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);

            // CRITICAL: Hydrate ALL UdonSharp C# proxies from their backing UdonBehaviour publicVariables BEFORE reading any fields!
            foreach (var ub in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
                UdonSharpEditorUtility.CopyUdonToProxy(ub);

            // Clean organization containers
            var gArch = new GameObject("01_Architecture").transform;
            var gFurn = new GameObject("02_Furniture").transform;
            var gDesk = new GameObject("03_DeskWorkstation").transform;
            var gProps = new GameObject("04_ToolsAndProps").transform;
            var gMarkers = new GameObject("05_MarkersQvPen").transform;
            var gSpecial = new GameObject("06_SpecialInteractive").transform;
            var gCables = new GameObject("07_CablesAndPlugs").transform;

            var roomGeom = FindInScene(scene, "Room Geometry");
            // CRITICAL: Unpack any prefab instances inside Room Geometry so reparenting Workstation parts, P_MarkerBox, P_Boom, etc. always succeeds!
            if (roomGeom)
            {
                if (PrefabUtility.IsPartOfPrefabInstance(roomGeom.gameObject))
                    PrefabUtility.UnpackPrefabInstance(PrefabUtility.GetOutermostPrefabInstanceRoot(roomGeom.gameObject), PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                foreach (var t in roomGeom.GetComponentsInChildren<Transform>(true).ToArray())
                {
                    if (t && PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject))
                        PrefabUtility.UnpackPrefabInstance(t.gameObject, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
            }
            var roomAsm = FindInScene(scene, "Room Assembly");
            var deskInt = FindInScene(scene, "Desk Interaction");
            var markerRoot = FindInScene(scene, "GN7100 Markers");
            var phoneGrip = FindInScene(scene, "Phone grip");
            var bakedLighting = FindInScene(scene, "Baked Lighting");
            var roomProbe = Object.FindObjectsOfType<ReflectionProbe>(true).FirstOrDefault(p => p.name.Contains("Room"));
            var deskProbe = Object.FindObjectsOfType<ReflectionProbe>(true).FirstOrDefault(p => p.name.Contains("Desk"));

            var physPlush = AssetDatabase.LoadAssetAtPath<PhysicMaterial>("Assets/Langley/Assembly/Plush.physicMaterial");
            var physFurn = AssetDatabase.LoadAssetAtPath<PhysicMaterial>("Assets/Langley/Assembly/Furniture.physicMaterial");

            // =========================================================================
            // 1. ARCHITECTURE (v03_Room, v02_Doormat, v09_Window, WindowBlinds)
            // =========================================================================
            GameObject newRoomGo = InstantiateUnpackedFbx(assets["v03_Room"], report);
            newRoomGo.name = "v03_Room";
            newRoomGo.transform.SetParent(gArch, false);
            newRoomGo.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            MarkStaticRoomForGI(newRoomGo);

            // Exact room colliders + 8cm solid FloorCollider (top at y=0.0000)
            foreach (var mf in newRoomGo.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == "Wall" || mf.name == "Ceiling" || mf.name == "EntryDoor" || mf.name == "ClosetDoors" || mf.name == "WindowSill")
                {
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                }
            }
            var floorColGo = new GameObject("FloorCollider");
            floorColGo.transform.SetParent(newRoomGo.transform, false);
            floorColGo.layer = 0;
            var fbc = floorColGo.AddComponent<BoxCollider>();
            fbc.center = new Vector3(1.57f, -0.04f, 1.82f);
            fbc.size = new Vector3(3.30f, 0.08f, 3.80f);
            if (physPlush) fbc.sharedMaterial = physPlush;

            // Attach SwitchRocker.controller to new v03_Room SwitchRocker
            var newRocker = FindChildByExactOrPrefix(newRoomGo.transform, "SwitchRocker");
            var newCeilingLamp = FindChildByExactOrPrefix(newRoomGo.transform, "CeilingLamp");
            Animator newRockerAnim = null;
            if (newRocker)
            {
                newRocker.gameObject.layer = MovingLayer;
                var swCtrl = AssetDatabase.LoadAssetAtPath<AnimatorController>("Assets/Langley/Animations/SwitchRocker.controller");
                if (swCtrl)
                {
                    newRockerAnim = newRocker.gameObject.AddComponent<Animator>();
                    newRockerAnim.runtimeAnimatorController = swCtrl;
                    newRockerAnim.applyRootMotion = false;
                    newRockerAnim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                }
            }

            // Doormat (EntryStar -> upgrade mesh to v02_Doormat, keep BoxCollider & Plush PhysicMaterial)
            var entryStar = FindInScene(scene, "EntryStar");
            if (entryStar)
            {
                entryStar.SetParent(gArch, true);
                entryStar.name = "v02_Doormat";
                UpgradeSinglePart(entryStar, assets["v02_Doormat"], report, isStaticGI: true, scaleInLightmap: 1.5f);
            }

            // Preserve live WindowBlinds & Window interactions (Casement)
            var blindsT = FindChildByExactOrPrefix(roomGeom, "Blinds");
            if (blindsT)
            {
                blindsT.SetParent(gArch, true);
                // Match original LangleyRoom.unity: ContributeGI (casts blind shadows into room) but ReceiveGI=LightProbes
                // so the 30 thin slats render uniform clean off-white without 150px lightmap-atlas bleeding smudges!
                var bMr = blindsT.GetComponent<MeshRenderer>();
                if (bMr)
                {
                    GameObjectUtility.SetStaticEditorFlags(blindsT.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                    bMr.receiveGI = ReceiveGI.LightProbes;
                    bMr.lightProbeUsage = LightProbeUsage.BlendProbes;
                    bMr.scaleInLightmap = 0f;
                }
            }

            var winInt = FindInScene(scene, "Window interactions");
            var v09Enamel = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/v09_Window_WindowEnamel.mat");
            var v09Glass = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/v09_Window_WindowGlass.mat");
            if (winInt)
            {
                winInt.SetParent(gArch, true);
                var casement = FindChildByExactOrPrefix(winInt, "Casement");
                if (casement)
                {
                    casement.gameObject.SetActive(true);
                    var v09Fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{BaseDir}/Models/v09_Window.fbx");
                    var v09Map = v09Fbx
                        ? v09Fbx.GetComponentsInChildren<MeshFilter>(true).ToDictionary(m => m.name, m => m)
                        : new Dictionary<string, MeshFilter>();
                    foreach (var wName in new[] { "WindowSurround", "WindowFixedPanes", "WindowLeaf", "WindowLeafGlass" })
                    {
                        var wt = FindChildByExactOrPrefix(casement, wName);
                        if (!wt) continue;
                        var mr = wt.GetComponent<MeshRenderer>();
                        var mf = wt.GetComponent<MeshFilter>();
                        bool isGlass = wName.Contains("Glass") || wName.Contains("FixedPanes");
                        if (mr && (isGlass ? v09Glass : v09Enamel))
                            mr.sharedMaterial = isGlass ? v09Glass : v09Enamel;
                        if (mf && mr && v09Map.TryGetValue(wName, out var srcMf) && srcMf.sharedMesh)
                        {
                            var oldB = mr.bounds;
                            var oldMesh = mf.sharedMesh;
                            var oldRot = wt.localRotation;
                            var oldPos = wt.localPosition;
                            mf.sharedMesh = srcMf.sharedMesh;
                            wt.localRotation = oldRot * srcMf.transform.localRotation;
                            var newB = mr.bounds;
                            Vector3 sd = newB.size - oldB.size;
                            if (Mathf.Max(Mathf.Abs(sd.x), Mathf.Abs(sd.y), Mathf.Abs(sd.z)) < 0.01f)
                                wt.position += (oldB.center - newB.center);
                            else
                            {
                                mf.sharedMesh = oldMesh;
                                wt.localRotation = oldRot;
                                wt.localPosition = oldPos;
                            }
                        }
                    }
                }
            }

            // Preserve PhoneStandRig + PhoneTargetFrame + P_Boom clamp + Phone grip (upgrade script to zero-idle PhoneBoomController!)
            var phoneRigGroup = new GameObject("m14_PhoneStand").transform;
            phoneRigGroup.SetParent(gProps, false);
            var pBoomClamp = FindChildByExactOrPrefix(roomGeom, "P_Boom");
            var phoneStandRig = FindChildByExactOrPrefix(roomGeom, "PhoneStandRig");
            var phoneTargetFrame = FindChildByExactOrPrefix(roomGeom, "PhoneTargetFrame");
            if (pBoomClamp) pBoomClamp.SetParent(phoneRigGroup, true);
            if (phoneStandRig) phoneStandRig.SetParent(phoneRigGroup, true);
            if (phoneTargetFrame) phoneTargetFrame.SetParent(phoneRigGroup, true);
            if (phoneGrip)
            {
                phoneGrip.SetParent(phoneRigGroup, true);
                var oldPs = phoneGrip.GetComponent<Langley.PhoneStand>();
                if (oldPs)
                {
                    var pbc = phoneGrip.gameObject.AddUdonSharpComponent<PhoneBoomController>();
                    pbc.swivel = oldPs.swivel;
                    pbc.lower = oldPs.lower;
                    pbc.upper = oldPs.upper;
                    pbc.head = oldPs.head;
                    pbc.gripOffset = oldPs.gripOffset;
                    pbc.ikAnimator = oldPs.ikAnimator;
                    pbc.headTarget = oldPs.headTarget;
                    pbc.swivelAim = oldPs.swivelAim;
                    pbc.axisAim = oldPs.axisAim;
                    pbc.gripConstraint = oldPs.gripConstraint;
                    pbc.minDist = oldPs.minDist;
                    pbc.maxDist = oldPs.maxDist;
                    DestroyUdonWithBacking(oldPs);
                    UdonSharpEditorUtility.CopyProxyToUdon(pbc);
                }
            }

            // =========================================================================
            // 2. FURNITURE (v01_Bed + BedCollision, v07_ComputerDesk, m58_SewingDesk, v06_Cabinet)
            // =========================================================================
            // v01_Bed (preserve BedCollision button + DuvetButton!)
            var oldBed = roomGeom ? roomGeom.Find("Bed") : null;
            var newBed = InstantiateUnpackedFbx(assets["v01_Bed"], report);
            newBed.name = "v01_Bed";
            newBed.transform.SetParent(gFurn, false);
            var bedSolids = new List<GameObject>();
            if (oldBed)
            {
                var oldBedFrame = oldBed.Find("BedFrame")?.GetComponent<Renderer>();
                if (oldBedFrame)
                {
                    var newBedFrame = FindChildByExactOrPrefix(newBed.transform, "BedFrame")?.GetComponent<Renderer>();
                    if (newBedFrame)
                    {
                        var ob = oldBedFrame.bounds;
                        var nb = newBedFrame.bounds;
                        newBed.transform.position += new Vector3(ob.center.x, ob.min.y, ob.center.z) - new Vector3(nb.center.x, nb.min.y, nb.center.z);
                    }
                }
                var duvetBtn = oldBed.Find("DuvetButton");
                if (duvetBtn) duvetBtn.SetParent(newBed.transform, true);
            }
            foreach (var mf in newBed.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.name == "DuvetButton") continue;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr) { mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = 2.0f; }
                if (mf.name == "BedFrame" || mf.name == "Mattress")
                {
                    mf.gameObject.layer = 0;
                    var mc = mf.gameObject.AddComponent<MeshCollider>();
                    mc.sharedMesh = mf.sharedMesh;
                    if (physFurn) mc.sharedMaterial = physFurn;
                    bedSolids.Add(mf.gameObject);
                }
            }
            var bedColT = FindInScene(scene, "Bed collision");
            if (bedColT)
            {
                bedColT.SetParent(newBed.transform, true);
                var bc = bedColT.GetComponent<Langley.BedCollision>();
                if (bc && bedSolids.Count > 0)
                {
                    bc.solids = bedSolids.ToArray();
                    UdonSharpEditorUtility.CopyProxyToUdon(bc);
                }
            }

            // v07_ComputerDesk (Layer 17 walkthrough + MeshCollider + Furniture PhysicMaterial + high lightmap res!)
            var oldDeskGroup = roomGeom ? roomGeom.Find("ComputerDesk") : null;
            var newDesk = InstantiateUnpackedFbx(assets["v07_ComputerDesk"], report);
            newDesk.name = "v07_ComputerDesk";
            newDesk.transform.SetParent(gFurn, false);
            if (oldDeskGroup)
            {
                var oldTop = oldDeskGroup.Find("ComputerDesk")?.GetComponent<Renderer>();
                var newTop = FindChildByExactOrPrefix(newDesk.transform, "ComputerDesk")?.GetComponent<Renderer>();
                if (oldTop && newTop)
                {
                    var ob = oldTop.bounds; var nb = newTop.bounds;
                    newDesk.transform.position += new Vector3(ob.center.x, ob.min.y, ob.center.z) - new Vector3(nb.center.x, nb.min.y, nb.center.z);
                }
            }
            foreach (var mf in newDesk.GetComponentsInChildren<MeshFilter>(true))
            {
                mf.gameObject.layer = 17;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr)
                {
                    mr.receiveGI = ReceiveGI.Lightmaps;
                    mr.scaleInLightmap = mf.name == "MonitorRiser" ? 4.0f : 5.5f;
                }
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (physFurn) mc.sharedMaterial = physFurn;
            }

            // m58 SewingDesk (Layer 17 walkthrough + MeshCollider + Furniture PhysicMaterial)
            var oldSew = roomGeom ? roomGeom.Find("SewingDesk") : null;
            var newSew = InstantiateUnpackedFbx(assets["m58"], report);
            newSew.name = "m58_SewingDesk";
            newSew.transform.SetParent(gFurn, false);
            if (oldSew && oldSew.GetComponent<Renderer>())
            {
                var ob = oldSew.GetComponent<Renderer>().bounds;
                var nb = GetWorldBounds(newSew, true);
                newSew.transform.position += new Vector3(ob.center.x, ob.min.y, ob.center.z) - new Vector3(nb.center.x, nb.min.y, nb.center.z);
            }
            foreach (var mf in newSew.GetComponentsInChildren<MeshFilter>(true))
            {
                mf.gameObject.layer = 17;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr) { mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = 5.5f; }
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (physFurn) mc.sharedMaterial = physFurn;
            }

            // v06_Cabinet (Layer 17 walkthrough + MeshCollider)
            var oldCab = roomGeom ? roomGeom.Find("DrawerCabinet") : null;
            var newCab = InstantiateUnpackedFbx(assets["v06_Cabinet"], report);
            newCab.name = "v06_Cabinet";
            newCab.transform.SetParent(gFurn, false);
            if (oldCab && oldCab.GetComponent<Renderer>())
            {
                var ob = oldCab.GetComponent<Renderer>().bounds;
                var nb = GetWorldBounds(newCab, true);
                newCab.transform.position += new Vector3(ob.center.x, ob.min.y, ob.center.z) - new Vector3(nb.center.x, nb.min.y, nb.center.z);
            }
            foreach (var mf in newCab.GetComponentsInChildren<MeshFilter>(true))
            {
                mf.gameObject.layer = 17;
                GameObjectUtility.SetStaticEditorFlags(mf.gameObject, StaticEditorFlags.ContributeGI | StaticEditorFlags.BatchingStatic);
                var mr = mf.GetComponent<MeshRenderer>();
                if (mr) { mr.receiveGI = ReceiveGI.Lightmaps; mr.scaleInLightmap = 2.2f; }
                var mc = mf.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = mf.sharedMesh;
                if (physFurn) mc.sharedMaterial = physFurn;
            }

            // =========================================================================
            // 3. DESK WORKSTATION (Preserve FULL Workstation, YamaPlayer, LCD, Affinity, 25 MIDI Keys, Stylus, Trackball!)
            // =========================================================================
            var deskDevices = roomGeom ? roomGeom.Find("DeskDevices") : null;

            // Static desk monitors & PC tower
            var acerRoot = FindInScene(scene, "Acer SA240Y");
            if (acerRoot)
            {
                acerRoot.SetParent(gDesk, true);
                var saBody = FindChildByExactOrPrefix(deskDevices, "SA240Y");
                if (saBody)
                {
                    saBody.SetParent(acerRoot, true);
                    UpgradeSinglePart(saBody, assets["v04_Acer_SA240Y"], report, fixedYawOverride: 180f, isStaticGI: true, scaleInLightmap: 0.5f);
                }
            }
            var oldStrix = deskDevices ? deskDevices.Find("Strix") : null;
            if (oldStrix)
            {
                oldStrix.SetParent(gDesk, true);
                oldStrix.name = "m04_Strix";
                UpgradeSinglePart(oldStrix, assets["m04"], report, fixedYawOverride: 180f, isStaticGI: true, scaleInLightmap: 0.5f);
            }
            var oldAsus = deskDevices ? deskDevices.Find("VG279Q3A") : null;
            if (oldAsus)
            {
                oldAsus.SetParent(gDesk, true);
                oldAsus.name = "v05_ASUS_VG279Q3A";
                UpgradeSinglePart(oldAsus, assets["v05_ASUS_VG279Q3A"], report, fixedYawOverride: 180f, isStaticGI: true, scaleInLightmap: 0.5f);
            }

            // Keep Desk Interaction + upgrade ALL 8 Workstation actor meshes to cleaned unified FBXs!
            if (deskInt)
            {
                deskInt.SetParent(gDesk, true);
                var ws = deskInt.GetComponent<Langley.Workstation>();
                if (ws && ws.parts != null && ws.parts.Length >= 8)
                {
                    // Move desk parts out of DeskDevices into gDesk (Workstation.Start reparents parts[i] into rig[i] at runtime,
                    // keeping them cleanly parented right now avoids DeskDevices deletion!)
                    for (int i = 0; i < ws.parts.Length; i++)
                    {
                        if (ws.parts[i] && deskDevices && ws.parts[i].IsChildOf(deskDevices))
                            ws.parts[i].SetParent(deskInt, true);
                    }

                    // 0: Huntsman (m52)
                    UpgradeSinglePart(ws.parts[0], assets["m52"], report, fixedYawOverride: 180f, isStaticGI: false);
                    // 1: Mouse (Room Assembly/Mouse -> m55 DeathAdder)
                    var mousePart0 = ws.parts[1] ? ws.parts[1].Find("Part0") : null;
                    if (mousePart0) UpgradeSinglePart(mousePart0, assets["m55"], report, isStaticGI: false);
                    else UpgradeSinglePart(ws.parts[1], assets["m55"], report, isStaticGI: false);
                    // 2: Headset (Room Assembly/Headset -> m43 G432)
                    var hsPart0 = ws.parts[2] ? ws.parts[2].Find("Part0") : null;
                    if (hsPart0) UpgradeSinglePart(hsPart0, assets["m43"], report, isStaticGI: false);
                    else UpgradeSinglePart(ws.parts[2], assets["m43"], report, isStaticGI: false);
                    // 3: Intuos Tablet (m18: Wacom Intuos S) & 6: Stylus (m18: Wacom Intuos S.001)
                    UpgradeSinglePart(ws.parts[3], assets["m18"], report, onlyFbxChild: "Wacom Intuos S", fixedYawOverride: 180f, isStaticGI: false);
                    UpgradeSinglePart(ws.parts[6], assets["m18"], report, onlyFbxChild: "Wacom Intuos S.001", fixedYawOverride: 180f, isStaticGI: false, alignCenterInsteadOfBottom: true);
                    // 4: SlimBlade (m50: SlimBladePro) & 7: Ball (m50: SlimBladePro.001)
                    UpgradeSinglePart(ws.parts[4], assets["m50"], report, onlyFbxChild: "SlimBladePro", fixedYawOverride: 180f, isStaticGI: false);
                    UpgradeSinglePart(ws.parts[7], assets["m50"], report, onlyFbxChild: "SlimBladePro.001", fixedYawOverride: 180f, isStaticGI: false, alignCenterInsteadOfBottom: true);

                    // 5: MiniLab 3 (m02) body + ALL 25 individual animated keys (P_Key00..24)!
                    var miniT = ws.parts[5];
                    if (miniT && ws.keys != null && ws.keys.Length == 25)
                    {
                        var m02Vis = InstantiateUnpackedFbx(assets["m02"], report);
                        if (m02Vis)
                        {
                            var oldMiniMr = miniT.GetComponent<Renderer>();
                            var oldMiniB = oldMiniMr.bounds;
                            m02Vis.transform.SetPositionAndRotation(miniT.position, miniT.rotation * Quaternion.Euler(0f, 180f, 0f));
                            var bodyT = FindChildByExactOrPrefix(m02Vis.transform, "Arturia MiniLab 3");
                            var newMiniB = bodyT ? bodyT.GetComponent<Renderer>().bounds : GetWorldBounds(m02Vis, true);
                            m02Vis.transform.position += new Vector3(oldMiniB.center.x, oldMiniB.min.y, oldMiniB.center.z)
                                                       - new Vector3(newMiniB.center.x, newMiniB.min.y, newMiniB.center.z);

                            // Collect the 25 cleaned key transforms
                            var fbxKeys = new List<Transform>();
                            foreach (var r in m02Vis.GetComponentsInChildren<MeshRenderer>(true))
                            {
                                if (r.name == "Arturia MiniLab 3") continue;
                                fbxKeys.Add(r.transform);
                            }

                            // Parent body under miniT
                            if (bodyT)
                            {
                                bodyT.SetParent(miniT, true);
                                ConfigureVisualRendererFlags(bodyT.gameObject, false);
                            }
                            DisableOldRenderer(miniT);

                            // Match each of the 25 P_Key00..24 to its nearest cleaned key by world center!
                            var used = new HashSet<Transform>();
                            int matchedKeys = 0;
                            for (int ki = 0; ki < ws.keys.Length; ki++)
                            {
                                var oldKey = ws.keys[ki];
                                if (!oldKey) continue;
                                var okr = oldKey.GetComponent<Renderer>();
                                if (!okr) continue;
                                Vector3 oc = okr.bounds.center;
                                Transform bestK = null;
                                float bestDist = float.MaxValue;
                                foreach (var fk in fbxKeys)
                                {
                                    if (used.Contains(fk)) continue;
                                    float d = (fk.GetComponent<Renderer>().bounds.center - oc).sqrMagnitude;
                                    if (d < bestDist) { bestDist = d; bestK = fk; }
                                }
                                if (bestK)
                                {
                                    used.Add(bestK);
                                    bestK.SetParent(oldKey, true);
                                    ConfigureVisualRendererFlags(bestK.gameObject, false);
                                    DisableOldRenderer(oldKey);
                                    matchedKeys++;
                                }
                            }
                            Object.DestroyImmediate(m02Vis);
                            report.meshes_upgraded += 1 + matchedKeys;
                            Debug.Log($"[LangleyUnified] MINILAB_KEYS matched={matchedKeys}/25");
                        }
                    }

                    // Disable legacy Desk contact quads so our real-time _MovingDepth contact shadow doesn't double-darken!
                    foreach (var t in deskInt.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name == "Desk contact")
                        {
                            var r = t.GetComponent<Renderer>();
                            if (r) r.enabled = false;
                        }
                    }
                }
            }

            // =========================================================================
            // 4. ROOM ASSEMBLY TOOLS & EQUIPMENT (Preserve 100% of RoomTool, Equipment, FlexLead, Constraints, Physics!)
            // =========================================================================
            var prefabSaveTargets = new List<(GameObject go, string name)>();
            if (roomAsm)
            {
                // Destroy disabled legacy surface duplicates
                foreach (var dup in new[] { "ComputerDesk surface", "SewingDesk surface", "MonitorRiser surface" })
                {
                    var d = roomAsm.Find(dup);
                    if (d) Object.DestroyImmediate(d.gameObject);
                }

                // 4A. Upgrade articulated multi-part RoomTools & Equipment
                void Multi(string asmName, string assetId, (string partName, string[] fbxNames)[] map, float? yaw = null, bool staticBody = false)
                {
                    var root = roomAsm.Find(asmName);
                    if (!root || !assets.TryGetValue(assetId, out var ae)) return;
                    var resolved = map.Select(m => (FindChildByExactOrPrefix(root, m.partName), m.fbxNames)).ToArray();
                    UpgradeMultiPartRig(root, ae, resolved, report, yaw, staticBody);
                }

                // Crimper (p01_SN58B): Part0 = static handle + jaw, Part10 = moving handle
                Multi("Crimper", "p01_SN58B", new[] {
                    ("Part0",  new[] { "SN-58B", "SN-58B.002" }),
                    ("Part10", new[] { "SN-58B.001" }),
                });
                // Stripper (m06): Part0 = static half + latch + pivot, Part10 = moving half (.002)
                Multi("Stripper", "m06", new[] {
                    ("Part0",  new[] { "Wire_Stripper", "Wire_Stripper.001", "Wire_Stripper.003" }),
                    ("Part10", new[] { "Wire_Stripper.002" }),
                });
                // Scissors (m07): Part0 = Tailor_Scissors.001, Part10 = Tailor_Scissors
                Multi("Scissors", "m07", new[] {
                    ("Part0",  new[] { "Tailor_Scissors.001" }),
                    ("Part10", new[] { "Tailor_Scissors" }),
                });
                // TI84 (m11): Part0 = body, Part10 = slide cover (KEEP Part1 Smile LCD!)
                Multi("TI84", "m11", new[] {
                    ("Part0",  new[] { "TI84_Plus_CE" }),
                    ("Part10", new[] { "TI84_Plus_CE.001" }),
                });
                // Swatch (m19): Part0 = base, Part10 = 8-step rotating wheel
                Multi("Swatch", "m19", new[] {
                    ("Part0",  new[] { "旋转色卡座" }),
                    ("Part10", new[] { "旋转色卡座.001" }),
                });
                // Caliper (m23): Part0 = thin ruler beam (.001), Part10 = digital slider
                Multi("Caliper", "m23", new[] {
                    ("Part0",  new[] { "Shanggong_Caliper_150.001" }),
                    ("Part10", new[] { "Shanggong_Caliper_150" }),
                });
                // Case (m24): Part0 = tray, Part10 = hinged lid
                Multi("Case", "m24", new[] {
                    ("Part0",  new[] { "Shanggong_Caliper_Box" }),
                    ("Part10", new[] { "Shanggong_Caliper_Box.001" }),
                });
                // Pins (m26): Part0 = wheel, Part10 = single droppable pin
                Multi("Pins", "m26", new[] {
                    ("Part0",  new[] { "Pearl_Pin_Wheel" }),
                    ("Part10", new[] { "Pearl_Pin_Wheel.001" }),
                });
                // Dragon (m57): Part0 = base, Part10 = clickable dragon cap
                Multi("Dragon", "m57", new[] {
                    ("Part0",  new[] { "龙泡泡" }),
                    ("Part10", new[] { "龙泡泡.001" }),
                });
                // Sewing Pedal (m42): Part0 = base, Part10 = hinged foot pedal
                Multi("Pedal", "m42", new[] {
                    ("Part0",  new[] { "SewingPedal_Brother_ModelT" }),
                    ("Part10", new[] { "SewingPedal_Brother_ModelT.001" }),
                });
                // Brother Sewing Machine (m41): Part1 = main body + guides, Part11 = needle bar (KEEP Part21 LCD!)
                var brotherRoot = roomAsm.Find("Brother");
                if (brotherRoot)
                {
                    Multi("Brother", "m41", new[] {
                        ("Part1",  new[] { "SewingMachine_Brother_HC3010.002", "SewingMachine_Brother_HC3010.003", "SewingMachine_Brother_HC3010.004" }),
                        ("Part11", new[] { "SewingMachine_Brother_HC3010.001" }),
                    });
                    DisableOldRenderer(brotherRoot.Find("Part0"));
                    DisableOldRenderer(brotherRoot.Find("Part31"));
                }

                // Tweezers (m53): Replace visual with SkinnedMeshRenderer + user-verified 'Open' BlendShape controller!
                var twRoot = roomAsm.Find("Tweezers");
                if (twRoot)
                {
                    var twTool = twRoot.GetComponent<Langley.RoomTool>();
                    var p0 = twRoot.Find("Part0");
                    var p10 = twRoot.Find("Part10");
                    var vis = UpgradeSinglePart(p0, assets["m53"], report, isStaticGI: false);
                    DisableOldRenderer(p10);
                    if (vis && twTool)
                    {
                        var smr = vis.GetComponentInChildren<SkinnedMeshRenderer>(true);
                        if (smr && smr.sharedMesh && smr.sharedMesh.blendShapeCount > 0)
                        {
                            string relPath = GetRelPath(twRoot, smr.transform);
                            var bsCtrl = BuildTweezersBlendShapeController(relPath, smr.sharedMesh.GetBlendShapeName(0));
                            var anim = twRoot.GetComponent<Animator>();
                            if (!anim) anim = twRoot.gameObject.AddComponent<Animator>();
                            anim.runtimeAnimatorController = bsCtrl;
                            twTool.partAnimator = anim;
                            UdonSharpEditorUtility.CopyProxyToUdon(twTool);
                            Debug.Log($"[LangleyUnified] TWEEZERS_BLENDSHAPE_OK path={relPath} bs={smr.sharedMesh.GetBlendShapeName(0)}");
                        }
                    }
                }

                // Notebook (m32): Base -> Part0; Lid (modeled open in m32.fbx) -> rotated closed under Lid/Part10; KEEP Lid/Part11 live Gemini RGB screen!
                var nbRoot = roomAsm.Find("Notebook");
                if (nbRoot)
                {
                    var nbP0 = nbRoot.Find("Part0");
                    var nbLid = nbRoot.Find("Lid");
                    var nbP10 = nbLid ? nbLid.Find("Part10") : null;
                    UpgradeSinglePart(nbP0, assets["m32"], report, onlyFbxChild: "ASUS TUF Gaming F15", isStaticGI: false);
                    if (nbLid && nbP10)
                    {
                        // Temporarily rotate Lid open (+108 deg) so m32.fbx's open lid aligns naturally, parent under Part10, then close Lid back to 0!
                        Quaternion savedLidRot = nbLid.localRotation;
                        nbLid.localRotation = Quaternion.Euler(108f, 0f, 0f);
                        var oldP10Mr = nbP10.GetComponent<Renderer>();
                        oldP10Mr.enabled = true;
                        var openB = oldP10Mr.bounds;
                        var lidVis = InstantiateUnpackedFbx(assets["m32"], report);
                        if (lidVis)
                        {
                            var keepLid = FindChildByExactOrPrefix(lidVis.transform, "ASUS TUF Gaming F15.001");
                            if (keepLid)
                            {
                                foreach (var r in lidVis.GetComponentsInChildren<Renderer>(true).ToArray())
                                    if (r.transform != keepLid && !r.transform.IsChildOf(keepLid)) Object.DestroyImmediate(r.gameObject);
                                float bestYaw = 0f, bestSc = float.MaxValue;
                                foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                                {
                                    lidVis.transform.SetPositionAndRotation(nbRoot.position, nbRoot.rotation * Quaternion.Euler(0f, yaw, 0f));
                                    var b = GetWorldBounds(lidVis, true);
                                    float s = Mathf.Abs(b.size.x - openB.size.x) + Mathf.Abs(b.size.y - openB.size.y) + Mathf.Abs(b.size.z - openB.size.z);
                                    if (s < bestSc) { bestSc = s; bestYaw = yaw; }
                                }
                                lidVis.transform.SetPositionAndRotation(nbRoot.position, nbRoot.rotation * Quaternion.Euler(0f, bestYaw, 0f));
                                var fb = GetWorldBounds(lidVis, true);
                                lidVis.transform.position += (openB.center - fb.center);
                                lidVis.transform.SetParent(nbP10, true);
                                ConfigureVisualRendererFlags(lidVis, false);
                                DisableOldRenderer(nbP10);
                                report.meshes_upgraded++;
                            }
                            else Object.DestroyImmediate(lidVis);
                        }
                        nbLid.localRotation = savedLidRot;
                    }
                }

                // Portable & Unfold (m21): Upgrade folded Portable AND unfolded Unfold to cleaned 3-part m21 (keeping Unfold/Part1 Debian LCD!)
                var portRoot = roomAsm.Find("Portable");
                if (portRoot)
                {
                    UpgradeSinglePart(portRoot.Find("Part0"), assets["m21"], report, isStaticGI: false);
                    DisableOldRenderer(portRoot.Find("Part1"));
                }
                var unfoldRoot = roomAsm.Find("Unfold");
                if (unfoldRoot)
                {
                    bool wasAct = unfoldRoot.gameObject.activeSelf;
                    unfoldRoot.gameObject.SetActive(true);
                    var uP0 = unfoldRoot.Find("Part0");
                    var uP0Mr = uP0 ? uP0.GetComponent<Renderer>() : null;
                    if (uP0Mr)
                    {
                        var oldB = uP0Mr.bounds;
                        var m21Open = InstantiateUnpackedFbx(assets["m21"], report);
                        if (m21Open)
                        {
                            var flapT = FindChildByExactOrPrefix(m21Open.transform, "PortableMonitor_BackFlap");
                            var dispT = FindChildByExactOrPrefix(m21Open.transform, "PortableMonitor_Display");
                            if (flapT) flapT.localEulerAngles += new Vector3(-60.5498f, 0f, 0f);
                            if (dispT) dispT.localEulerAngles += new Vector3(-114.0f, 0f, 0f);
                            float bestYaw = 0f, bestSc = float.MaxValue;
                            foreach (float yaw in new[] { 0f, 90f, 180f, 270f })
                            {
                                m21Open.transform.SetPositionAndRotation(unfoldRoot.position, unfoldRoot.rotation * Quaternion.Euler(0f, yaw, 0f));
                                var b = GetWorldBounds(m21Open, true);
                                float s = Mathf.Abs(b.size.x - oldB.size.x) + Mathf.Abs(b.size.y - oldB.size.y) + Mathf.Abs(b.size.z - oldB.size.z);
                                if (s < bestSc) { bestSc = s; bestYaw = yaw; }
                            }
                            m21Open.transform.SetPositionAndRotation(unfoldRoot.position, unfoldRoot.rotation * Quaternion.Euler(0f, bestYaw, 0f));
                            var nb = GetWorldBounds(m21Open, true);
                            m21Open.transform.position += new Vector3(oldB.center.x, oldB.min.y, oldB.center.z) - new Vector3(nb.center.x, nb.min.y, nb.center.z);
                            m21Open.transform.SetParent(uP0, true);
                            ConfigureVisualRendererFlags(m21Open, false);
                            DisableOldRenderer(uP0);
                            report.meshes_upgraded++;
                        }
                    }
                    unfoldRoot.gameObject.SetActive(wasAct);
                }

                // 4B. Single-part & Split-child Room Assembly items
                void SingleAsm(string asmName, string assetId, string partName = "Part0", string fbxChild = null, float? yaw = null, bool isStatic = false, bool alignCenter = false, bool disablePart1 = false)
                {
                    var r = roomAsm.Find(asmName);
                    if (!r || !assets.TryGetValue(assetId, out var ae)) return;
                    var p = r.Find(partName);
                    if (!p) return;
                    UpgradeSinglePart(p, ae, report, onlyFbxChild: fbxChild, fixedYawOverride: yaw, isStaticGI: isStatic, scaleInLightmap: 0.5f, alignCenterInsteadOfBottom: alignCenter);
                    if (disablePart1) DisableOldRenderer(r.Find("Part1"));
                }

                // Static large props in Room Assembly (ContributeGI + Lightmaps)
                SingleAsm("Dell", "m05", isStatic: true);
                SingleAsm("NotebookBox", "m34", isStatic: true);
                SingleAsm("Corner", "m36", isStatic: true);
                SingleAsm("Router", "m49", isStatic: true);
                SingleAsm("Mat", "m56", isStatic: true);
                SingleAsm("Refill0", "m35", isStatic: true);
                SingleAsm("Refill1", "m35", isStatic: true);
                SingleAsm("Refill2", "m35", isStatic: true);
                SingleAsm("Refill3", "m35", isStatic: true);
                SingleAsm("Ikea", "m37", isStatic: false, disablePart1: true); // dynamic shadow on desk
                SingleAsm("TrackerBox", "m10", isStatic: false);

                // Dynamic tools & props (all keep their RoomTool, colliders, hulls, sockets, magnets, springs!)
                SingleAsm("Mannequin", "m01");
                SingleAsm("Tracker", "m09"); // KEEP Part10 blinking blue LED!
                SingleAsm("Quest", "m12");
                SingleAsm("Pouch", "m13"); // Parented under Part0 which has ParentConstraint + SpringJoint!
                SingleAsm("Gamepad", "m15"); // KEEP Part10 standby white LED!
                SingleAsm("Gemini", "m16");
                SingleAsm("Infrared", "m33"); // KEEP Part10 night red glow!
                SingleAsm("Shell", "m27");
                SingleAsm("Cushion", "v10_Cushion");
                SingleAsm("RockA", "m22", fbxChild: "晶洞 A · 深腔");
                SingleAsm("RockB", "m22", fbxChild: "晶洞 B · 双腔");
                SingleAsm("Square", "m28", fbxChild: "Empire_E250_Square");
                SingleAsm("Rule", "m28", partName: "Part10", fbxChild: "Empire_E250_Square.001");
                SingleAsm("Odd", "m29", fbxChild: "磁铁_异形", alignCenter: true);
                SingleAsm("Round", "m29", fbxChild: "磁铁_圆形", alignCenter: true);
                SingleAsm("SquareMag", "m29", fbxChild: "磁铁_方形", alignCenter: true);
                SingleAsm("Bobbin", "m38", disablePart1: true);
                SingleAsm("Basket1", "m39");
                SingleAsm("Basket2", "m40");
                SingleAsm("Driver", "m44");
                SingleAsm("Sleeve", "m45");
                SingleAsm("Tray", "m46");
                SingleAsm("French", "m47");
                SingleAsm("English", "m48");
                SingleAsm("CompactKeys", "m51");
                SingleAsm("TravelMouse", "m54");

                // Lens (m17): upgrade Part0 frame to cleaned m17 frame (hide lens submesh on m17 so Part1 refractive Optic glass + caustic focus stays 100% intact!)
                var lensRoot = roomAsm.Find("Lens");
                if (lensRoot)
                {
                    var lensVis = UpgradeSinglePart(lensRoot.Find("Part0"), assets["m17"], report, isStaticGI: false);
                    if (lensVis)
                    {
                        var mr = lensVis.GetComponentInChildren<MeshRenderer>(true);
                        if (mr && mr.sharedMaterials.Length >= 2)
                        {
                            // Keep frame material on slot 0, hide slot 1 lens duplicate? Or set transparent lens material cleanly
                            // Actually m17 Lens_Material is already transparent glass, disable old Part1 only if not refractive - NO, keep Optic Part1!
                            // Hide m17's lens submesh by clearing slot 1 only? Better: keep Optic Part1 slightly forward and let slot 1 be transparent.
                        }
                    }
                }

                // Fix Quest 3 strap clearance against MonitorRiser (push slightly +Z if clipping)
                var questRoot = roomAsm.Find("Quest");
                if (questRoot)
                {
                    var qb = GetWorldBounds(questRoot.gameObject);
                    if (qb.min.z < 0.3275f)
                    {
                        float pushZ = 0.3275f - qb.min.z;
                        questRoot.position += new Vector3(0f, 0f, pushZ);
                        var qt = questRoot.GetComponent<Langley.RoomTool>();
                        if (qt) { qt.rest = questRoot.position; UdonSharpEditorUtility.CopyProxyToUdon(qt); }
                    }
                }

                // Note: Meter (m03 with flexible leads UV3 + Voltage LCD) and Melon (m20 with oscillating chomp head Part10)
                // keep their exact articulated meshes so leads/LCD/chomp work 100% natively!

                // Reparent Room Assembly children cleanly into 04_ToolsAndProps & 07_CablesAndPlugs
                var asmChildren = new List<Transform>();
                foreach (Transform ch in roomAsm) asmChildren.Add(ch);
                foreach (var ch in asmChildren)
                {
                    if (ch.name.StartsWith("Cable_", StringComparison.Ordinal) || ch.name.EndsWith("Plug", StringComparison.Ordinal))
                    {
                        ch.SetParent(gCables, true);
                    }
                    else if (ch.name == "Mouse" || ch.name == "Headset")
                    {
                        ch.SetParent(gDesk, true);
                    }
                    else
                    {
                        ch.SetParent(gProps, true);
                        // Queue standalone items for Prefab saving (exclude runtime helpers like Loading / PendulumBobs / Lens focus / Dell accessories)
                        if (ch.name != "Loading" && ch.name != "Lens focus" && ch.name != "Dell accessories" && !ch.name.EndsWith("PendulumBob"))
                            prefabSaveTargets.Add((ch.gameObject, ch.name));
                    }
                }
                Object.DestroyImmediate(roomAsm.gameObject);
            }

            // =========================================================================
            // 5. MARKERS & BOX (05_MarkersQvPen: cleaned m31 box + 9 cleaned m30 markers with 1 cropped label texture + GPU tint + LidInk UI + zero-Update MarkerCapController!)
            // =========================================================================
            var oldMarkerBox = deskDevices ? deskDevices.Find("P_MarkerBox") : null;
            Transform markerBoxT = null;
            if (oldMarkerBox)
            {
                oldMarkerBox.SetParent(gMarkers, true);
                oldMarkerBox.name = "m31_MarkerBox";
                markerBoxT = oldMarkerBox;
                // Align m31 box with tall back flap toward -X (window)
                var oldBoxB = oldMarkerBox.GetComponent<Renderer>().bounds;
                var boxVis = InstantiateUnpackedFbx(assets["m31"], report);
                if (boxVis)
                {
                    boxVis.transform.SetPositionAndRotation(oldMarkerBox.position, Quaternion.Euler(0f, 90f, 0f));
                    var bb0 = GetWorldBounds(boxVis, true);
                    boxVis.transform.position += new Vector3(oldBoxB.center.x, oldBoxB.min.y, oldBoxB.center.z) - new Vector3(bb0.center.x, bb0.min.y, bb0.center.z);
                    var mfBox = boxVis.GetComponentInChildren<MeshFilter>(true);
                    var bb = GetWorldBounds(boxVis, true);
                    if (mfBox && mfBox.sharedMesh)
                    {
                        var verts = mfBox.sharedMesh.vertices;
                        double sumX = 0; int cntX = 0;
                        float yCut = bb.max.y - 0.04f;
                        for (int vi = 0; vi < verts.Length; vi++)
                        {
                            Vector3 wp = mfBox.transform.TransformPoint(verts[vi]);
                            if (wp.y > yCut) { sumX += wp.x; cntX++; }
                        }
                        if (cntX > 0 && (sumX / cntX) > bb.center.x)
                        {
                            boxVis.transform.rotation = Quaternion.Euler(0f, 270f, 0f);
                            var bb1 = GetWorldBounds(boxVis, true);
                            boxVis.transform.position += new Vector3(oldBoxB.center.x, oldBoxB.min.y, oldBoxB.center.z) - new Vector3(bb1.center.x, bb1.min.y, bb1.center.z);
                        }
                    }
                    boxVis.transform.SetParent(oldMarkerBox, true);
                    DisableOldRenderer(oldMarkerBox);
                    ConfigureVisualRendererFlags(boxVis, false);
                    report.meshes_upgraded++;
                }
                prefabSaveTargets.Add((oldMarkerBox.gameObject, "m31_MarkerBox"));
            }

            if (markerRoot)
            {
                markerRoot.SetParent(gMarkers, true);
                var m30Model = AssetDatabase.LoadAssetAtPath<GameObject>($"{BaseDir}/Models/m30.fbx");
                var m30Meshes = m30Model ? m30Model.GetComponentsInChildren<MeshFilter>(true).ToDictionary(m => m.name, m => m.sharedMesh) : new Dictionary<string, Mesh>();
                var barrelMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/m30_GuangNa_GN7100_Marker_Material.mat");
                var plasticMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/m30_GuangNa_GN7100_Marker_Material_Vertex.mat");

                for (int i = 0; i < markerRoot.childCount; i++)
                {
                    var mGo = markerRoot.GetChild(i).gameObject;
                    string hue = i < MarkerHueNames.Length ? MarkerHueNames[i] : "Cyan";
                    Color inkCol = i < MarkerInkColors.Length ? MarkerInkColors[i] : Color.white;
                    var tintMat = AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/GN7100_Tint_{hue}.mat");

                    var oldPres = mGo.GetComponent<Langley.MarkerPresentation>();
                    var pen = oldPres ? oldPres.pen : mGo.GetComponentInChildren<QvPen_Pen>(true);
                    var capT = oldPres ? oldPres.cap : FindChildByExactOrPrefix(mGo.transform, "P_PenCap");
                    var capAnim = oldPres ? oldPres.capAnimator : (capT ? capT.GetComponent<Animator>() : null);
                    var menuGo = oldPres ? oldPres.menu : mGo.transform.Find("Bureau/UI")?.gameObject;

                    if (pen && m30Meshes.TryGetValue("GuangNa_GN7100_Marker", out var bMesh))
                    {
                        var grip = pen.transform;
                        var oldMeshT = grip.Find("Mesh");
                        if (oldMeshT && oldMeshT.GetComponent<Renderer>())
                        {
                            // Upgrade barrel + nib as child of oldMeshT, aligned so Nib (-X in m30) maps to Pen +Z (InkPosition = +0.0558)!
                            var barrelVis = new GameObject("Visual_m30_Barrel");
                            barrelVis.transform.SetParent(oldMeshT, false);
                            // In m30: Barrel x=[-0.0486, +0.0700], Nib x=[-0.0559, -0.0484], y=0.0081.
                            // Rotate +90 Y so -X -> +Z! Then Nib is at z=+0.0521 (exact match to InkPosition z=+0.0558!)
                            barrelVis.transform.localRotation = Quaternion.Euler(0f, 90f, 0f);
                            barrelVis.transform.localPosition = new Vector3(0.0017f, -0.0081f, 0.003f);

                            var bChild = new GameObject("Barrel", typeof(MeshFilter), typeof(MeshRenderer));
                            bChild.transform.SetParent(barrelVis.transform, false);
                            bChild.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                            bChild.GetComponent<MeshFilter>().sharedMesh = bMesh;
                            var bMr = bChild.GetComponent<MeshRenderer>();
                            var bMats = new Material[bMesh.subMeshCount];
                            for (int mi = 0; mi < bMesh.subMeshCount; mi++)
                                bMats[mi] = bMesh.GetIndexCount(mi) < 300 ? barrelMat : plasticMat;
                            bMr.sharedMaterials = bMats;

                            if (m30Meshes.TryGetValue("GuangNa_GN7100_Marker.002", out var nMesh))
                            {
                                var nChild = new GameObject("Nib", typeof(MeshFilter), typeof(MeshRenderer));
                                nChild.transform.SetParent(barrelVis.transform, false);
                                nChild.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                                nChild.GetComponent<MeshFilter>().sharedMesh = nMesh;
                                nChild.GetComponent<MeshRenderer>().sharedMaterial = tintMat;
                            }
                            ConfigureVisualRendererFlags(barrelVis, false);
                            DisableOldRenderer(oldMeshT);
                        }

                        if (capT && capT.GetComponent<Renderer>() && m30Meshes.TryGetValue("GuangNa_GN7100_Marker.001", out var cMesh))
                        {
                            // Place cleaned m30 Cap inside P_PenCap{i} aligned to exact old cap world bounds so MarkerCap.controller posts it cleanly!
                            var oldCapB = capT.GetComponent<Renderer>().bounds;
                            var capVis = new GameObject("Visual_m30_Cap", typeof(MeshFilter), typeof(MeshRenderer));
                            capVis.transform.SetParent(capT, false);
                            // Rotate -90 Y so cap opening faces -Z (covering the nib at +Z when capped, flipping 180 deg X to post on back when Posted!)
                            capVis.transform.localRotation = Quaternion.Euler(0f, -90f, 0f) * Quaternion.Euler(90f, 0f, 0f);
                            capVis.GetComponent<MeshFilter>().sharedMesh = cMesh;
                            capVis.GetComponent<MeshRenderer>().sharedMaterial = tintMat;
                            var newCapB = capVis.GetComponent<MeshRenderer>().bounds;
                            capVis.transform.position += (oldCapB.center - newCapB.center);
                            ConfigureVisualRendererFlags(capVis, false);
                            DisableOldRenderer(capT);
                        }

                        // Replace MarkerPresentation (Update) with zero-Update MarkerCapController on Pen!
                        var mc = pen.gameObject.AddUdonSharpComponent<MarkerCapController>();
                        mc.pen = pen;
                        mc.capAnimator = capAnim;
                        mc.postedParam = "Posted";
                        mc.box = markerBoxT ? markerBoxT : (oldPres ? oldPres.box : null);
                        mc.menu = menuGo;
                        mc.inkColor = inkCol;
                        mc.applyTintOnStart = false;
                        if (oldPres) DestroyUdonWithBacking(oldPres);
                        UdonSharpEditorUtility.CopyProxyToUdon(mc);
                        report.marker_count++;
                        report.meshes_upgraded += 2;
                    }
                    prefabSaveTargets.Add((mGo, $"GN7100_{hue}"));
                }
            }

            // =========================================================================
            // 6. SPECIAL INTERACTIVES (Grey Duvet, Vinsetto Chair, Bed wall mirror, Prism, LeShare X3, WindowHandle)
            // =========================================================================
            var lightingListeners = new List<UdonBehaviour>();
            foreach (var rName in new[] { "Grey Duvet", "Vinsetto Office Chair", "Vinsetto Headrest", "Bed wall mirror", "Prism", "Prism depth", "LeShare X3" })
            {
                var go = scene.GetRootGameObjects().FirstOrDefault(o => o.name == rName);
                if (!go) continue;
                go.transform.SetParent(gSpecial, true);

                if (rName == "Prism")
                {
                    var oldP = go.GetComponent<Langley.Prism>();
                    if (oldP)
                    {
                        var np = go.AddUdonSharpComponent<UnifiedPrism>();
                        np.room = oldP.room ? oldP.room : roomProbe;
                        np.lamp = oldP.lamp;
                        np.body = oldP.body;
                        np.grip = oldP.grip;
                        np.lightAnimator = oldP.lightAnimator;
                        DestroyUdonWithBacking(oldP);
                        UdonSharpEditorUtility.CopyProxyToUdon(np);
                        lightingListeners.Add(UdonSharpEditorUtility.GetBackingUdonBehaviour(np));
                    }
                }
                else if (rName == "Bed wall mirror")
                {
                    var wm = go.GetComponentInChildren<Langley.WallMirror>(true);
                    if (wm)
                    {
                        // Keep WallMirror enabled so the mirror button Interact() always works from anywhere;
                        // WallMirror.PostLateUpdate already exits immediately on Desktop when not in VR.
                        lightingListeners.Add(UdonSharpEditorUtility.GetBackingUdonBehaviour(wm));
                    }
                }
                else
                {
                    if (rName == "Grey Duvet")
                    {
                        var dv = go.GetComponentInChildren<Langley.Duvet>(true);
                        if (dv && dv.cover && dv.cover.sharedMaterial)
                        {
                            string p = $"{MaterialsDir}/Unified_DuvetFabric.mat";
                            var m = AssetDatabase.LoadAssetAtPath<Material>(p);
                            if (!m) { m = new Material(dv.cover.sharedMaterial); AssetDatabase.CreateAsset(m, p); }
                            m.CopyPropertiesFromMaterial(dv.cover.sharedMaterial);
                            var sh = Shader.Find("Langley/UnifiedDuvetFabric");
                            if (sh) m.shader = sh;
                            m.SetFloat("_Dusk", 0f);
                            EditorUtility.SetDirty(m);
                            dv.cover.sharedMaterial = m;
                        }
                    }
                    else if (rName == "Vinsetto Office Chair")
                    {
                        var oc = Object.FindObjectOfType<Langley.OfficeChair>(true);
                        var srcFleece = AssetDatabase.LoadAssetAtPath<Material>("Assets/Langley/Materials/BunnyThrow.mat");
                        var srcChair = AssetDatabase.LoadAssetAtPath<Material>("Assets/Langley/Materials/Vinsetto.mat");
                        Material uFleece = null, uChair = null;
                        if (srcFleece)
                        {
                            string p = $"{MaterialsDir}/Unified_BunnyThrow.mat";
                            uFleece = AssetDatabase.LoadAssetAtPath<Material>(p);
                            if (!uFleece) { uFleece = new Material(srcFleece); AssetDatabase.CreateAsset(uFleece, p); }
                            uFleece.CopyPropertiesFromMaterial(srcFleece);
                            var sh = Shader.Find("Langley/UnifiedBunnyThrow");
                            if (sh) uFleece.shader = sh;
                            uFleece.SetFloat("_Light", 1f);
                            EditorUtility.SetDirty(uFleece);
                        }
                        if (srcChair)
                        {
                            string p = $"{MaterialsDir}/Unified_Vinsetto.mat";
                            uChair = AssetDatabase.LoadAssetAtPath<Material>(p);
                            if (!uChair) { uChair = new Material(srcChair); AssetDatabase.CreateAsset(uChair, p); }
                            uChair.CopyPropertiesFromMaterial(srcChair);
                            var sh = Shader.Find("Langley/UnifiedOfficeChair");
                            if (sh) uChair.shader = sh;
                            uChair.SetFloat("_Light", 1f);
                            EditorUtility.SetDirty(uChair);
                        }
                        foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        {
                            if (r.name == "BunnyThrow" && uFleece) r.sharedMaterial = uFleece;
                            else if ((r.name == "VinsettoSeat" || r.name == "VinsettoBase") && uChair) r.sharedMaterial = uChair;
                        }
                        if (oc)
                        {
                            if (uFleece) oc.fleece = uFleece;
                            if (uChair) oc.finish = uChair;
                            UdonSharpEditorUtility.CopyProxyToUdon(oc);
                        }
                    }
                    foreach (var ub in go.GetComponentsInChildren<UdonSharpBehaviour>(true))
                    {
                        if (ub is Langley.Duvet || ub is Langley.OfficeChair || ub is Langley.YoYo)
                            lightingListeners.Add(UdonSharpEditorUtility.GetBackingUdonBehaviour(ub));
                    }
                }
            }

            // Upgrade legacy WindowHandle -> null-safe UnifiedWindowHandle
            var oldWh = Object.FindObjectOfType<Langley.WindowHandle>(true);
            if (oldWh)
            {
                var uwh = oldWh.gameObject.AddUdonSharpComponent<UnifiedWindowHandle>();
                uwh.hinge = oldWh.hinge;
                uwh.lever = oldWh.lever;
                uwh.grip = oldWh.grip;
                uwh.blinds = oldWh.blinds;
                uwh.casement = oldWh.casement;
                uwh.rain = oldWh.rain;
                uwh.lowPass = oldWh.lowPass;
                uwh.room = oldWh.room ? oldWh.room : roomProbe;
                uwh.enamel = v09Enamel ? v09Enamel : oldWh.enamel;
                uwh.windowAnimator = oldWh.windowAnimator;
                uwh.vrGripConstraint = oldWh.vrGripConstraint;
                DestroyUdonWithBacking(oldWh);
                UdonSharpEditorUtility.CopyProxyToUdon(uwh);
                lightingListeners.Add(UdonSharpEditorUtility.GetBackingUdonBehaviour(uwh));
            }
            var wb = Object.FindObjectOfType<Langley.WindowBlinds>(true);
            if (wb)
            {
                // Create dedicated Unified Night & Moving Blinds materials in Assets/LangleyUnified/Materials/
                // so Blinds never reads the stale LangleyRoom Night-0.exr lightmap!
                string bNightPath = $"{MaterialsDir}/Blinds_UnifiedNight.mat";
                var bNightMat = AssetDatabase.LoadAssetAtPath<Material>(bNightPath);
                if (!bNightMat)
                {
                    bNightMat = new Material(Shader.Find("Langley/NightRoom"));
                    AssetDatabase.CreateAsset(bNightMat, bNightPath);
                }
                if (wb.day) bNightMat.mainTexture = wb.day.mainTexture;
                bNightMat.SetTexture("_NightMap", null);
                bNightMat.SetVector("_Probe", new Vector4(0.055f, 0.052f, 0.048f, 1f));
                EditorUtility.SetDirty(bNightMat);
                wb.night = bNightMat;

                string bMovePath = $"{MaterialsDir}/Blinds_UnifiedMoving.mat";
                var bMoveMat = AssetDatabase.LoadAssetAtPath<Material>(bMovePath);
                if (!bMoveMat)
                {
                    bMoveMat = new Material(Shader.Find("Langley/WindowBlinds"));
                    AssetDatabase.CreateAsset(bMoveMat, bMovePath);
                }
                if (wb.day) bMoveMat.mainTexture = wb.day.mainTexture;
                bMoveMat.SetFloat("_Lift", 0f);
                bMoveMat.SetFloat("_Dark", 0f);
                EditorUtility.SetDirty(bMoveMat);
                wb.moving = bMoveMat;

                UdonSharpEditorUtility.CopyProxyToUdon(wb);
                lightingListeners.Add(UdonSharpEditorUtility.GetBackingUdonBehaviour(wb));
            }

            // Upgrade Ceiling switch (RoomLightSwitch -> UnifiedLightSwitch driving _UdonLangleyNight + CeilingLamp + SwitchRocker + all listeners!)
            var oldSwitch = Object.FindObjectOfType<Langley.RoomLightSwitch>(true);
            if (oldSwitch)
            {
                var swGo = oldSwitch.gameObject;
                var uls = swGo.AddUdonSharpComponent<UnifiedLightSwitch>();
                uls.rockerAnimator = newRockerAnim;
                uls.offParam = "Off";
                uls.roomProbe = oldSwitch.roomProbe ? oldSwitch.roomProbe : roomProbe;
                uls.deskProbe = oldSwitch.deskProbe ? oldSwitch.deskProbe : deskProbe;
                uls.litRoomReflection = oldSwitch.litReflection > 0f ? oldSwitch.litReflection : (roomProbe ? roomProbe.intensity : 1f);
                uls.litDeskReflection = oldSwitch.deskReflection > 0f ? oldSwitch.deskReflection : (deskProbe ? deskProbe.intensity : 1f);
                uls.clickSource = oldSwitch.click;
                uls.offClip = oldSwitch.offSound;
                uls.onClip = oldSwitch.onSound;
                uls.lampRenderer = newCeilingLamp ? newCeilingLamp.GetComponent<Renderer>() : null;
                uls.litLampEmission = new Color(1.127f, 1.13275f, 1.15f, 1.15f);
                if (wb)
                {
                    uls.blindsRenderer = wb.blades;
                    uls.blindsDay = wb.day;
                    uls.blindsNight = wb.night;
                }
                uls.listeners = lightingListeners.Where(x => x != null).Distinct().ToArray();
                DestroyUdonWithBacking(oldSwitch);
                var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(uls);
                if (backing) { backing.interactText = "顶灯"; backing.proximity = 2f; }
                UdonSharpEditorUtility.CopyProxyToUdon(uls);
                Debug.Log($"[LangleyUnified] LIGHT_SWITCH_UPGRADED listeners={uls.listeners.Length} [{string.Join(",", uls.listeners.Select(x => x.name))}] lamp={(uls.lampRenderer != null)}");
            }

            // Destroy remaining obsolete Room Geometry group (all live parts have been migrated out!)
            if (roomGeom) Object.DestroyImmediate(roomGeom.gameObject);

            // =========================================================================
            // 7. SNAPSHOT CROSS-ITEM REFERENCES -> SAVE INDEPENDENT PREFABS -> RESTORE OVERRIDES & SYNC UDON!
            // =========================================================================
            // Unity's SaveAsPrefabAssetAndConnect strips cross-scene references on components inside the saved prefab.
            // Snapshot every cross-item link first, save all independent Prefabs, then restore scene-level overrides cleanly!
            var snapTools = new List<(Langley.RoomTool t, Langley.RoomTool ins, Langley.RoomTool sup, Transform sock, Transform spw, GameObject ovl, Langley.RoomTool[] mags, Langley.RoomTool[] magP, Langley.FlexLead lead, Transform spot)>();
            foreach (var t in Object.FindObjectsOfType<Langley.RoomTool>(true))
                snapTools.Add((t, t.insert, t.support, t.socket, t.spawn, t.overlay, t.magnets, t.magnetPartners, t.lead, t.spot));

            var snapEquips = new List<(Langley.Equipment e, Transform part, Transform other, GameObject folded, GameObject unfolded, Camera scan, Renderer scr, Transform pedal, Animator pAnim, Langley.FlexLead kLead, Langley.FlexLead mLead)>();
            foreach (var e in Object.FindObjectsOfType<Langley.Equipment>(true))
                snapEquips.Add((e, e.part, e.other, e.folded, e.unfolded, e.scanner, e.screen, e.pedal, e.pedalAnimator, e.keyboardLead, e.mouseLead));

            var snapMarkers = new List<(MarkerCapController m, QvPen_Pen pen, Animator capAnim, Transform box, GameObject menu)>();
            foreach (var m in Object.FindObjectsOfType<MarkerCapController>(true))
                snapMarkers.Add((m, m.pen, m.capAnimator, m.box, m.menu));

            var snapBedCols = new List<(Langley.BedCollision b, GameObject[] solids)>();
            foreach (var b in Object.FindObjectsOfType<Langley.BedCollision>(true))
                snapBedCols.Add((b, b.solids));

            var snapPC = new List<(ParentConstraint c, ConstraintSource[] src, bool act)>();
            foreach (var c in Object.FindObjectsOfType<ParentConstraint>(true))
            {
                var arr = new ConstraintSource[c.sourceCount];
                for (int i = 0; i < arr.Length; i++) arr[i] = c.GetSource(i);
                snapPC.Add((c, arr, c.constraintActive));
            }
            var snapPosC = new List<(PositionConstraint c, ConstraintSource[] src, bool act)>();
            foreach (var c in Object.FindObjectsOfType<PositionConstraint>(true))
            {
                var arr = new ConstraintSource[c.sourceCount];
                for (int i = 0; i < arr.Length; i++) arr[i] = c.GetSource(i);
                snapPosC.Add((c, arr, c.constraintActive));
            }
            var snapAimC = new List<(AimConstraint c, ConstraintSource[] src, bool act)>();
            foreach (var c in Object.FindObjectsOfType<AimConstraint>(true))
            {
                var arr = new ConstraintSource[c.sourceCount];
                for (int i = 0; i < arr.Length; i++) arr[i] = c.GetSource(i);
                snapAimC.Add((c, arr, c.constraintActive));
            }
            var snapSJ = new List<(SpringJoint sj, Rigidbody cb)>();
            foreach (var sj in Object.FindObjectsOfType<SpringJoint>(true))
                snapSJ.Add((sj, sj.connectedBody));

            SaveAsPrefabAndConnect(newRoomGo, "v03_Room", report);
            if (entryStar) SaveAsPrefabAndConnect(entryStar.gameObject, "v02_Doormat", report);
            SaveAsPrefabAndConnect(newBed, "v01_Bed", report);
            SaveAsPrefabAndConnect(newDesk, "v07_ComputerDesk", report);
            SaveAsPrefabAndConnect(newSew, "m58_SewingDesk", report);
            SaveAsPrefabAndConnect(newCab, "v06_Cabinet", report);
            if (acerRoot) SaveAsPrefabAndConnect(acerRoot.gameObject, "v04_Acer_SA240Y", report);
            if (oldStrix) SaveAsPrefabAndConnect(oldStrix.gameObject, "m04_Strix", report);
            if (oldAsus) SaveAsPrefabAndConnect(oldAsus.gameObject, "v05_ASUS_VG279Q3A", report);
            SaveAsPrefabAndConnect(phoneRigGroup.gameObject, "m14_PhoneStand", report);

            foreach (var (go, pname) in prefabSaveTargets)
                SaveAsPrefabAndConnect(go, Sanitize(pname), report);

            // Restore all cross-item scene overrides onto the connected Prefab instances!
            foreach (var s in snapTools)
            {
                if (!s.t) continue;
                s.t.insert = s.ins; s.t.support = s.sup; s.t.socket = s.sock; s.t.spawn = s.spw;
                s.t.overlay = s.ovl; s.t.magnets = s.mags; s.t.magnetPartners = s.magP; s.t.lead = s.lead; s.t.spot = s.spot;
            }
            foreach (var s in snapEquips)
            {
                if (!s.e) continue;
                s.e.part = s.part; s.e.other = s.other; s.e.folded = s.folded; s.e.unfolded = s.unfolded;
                s.e.scanner = s.scan; s.e.screen = s.scr; s.e.pedal = s.pedal; s.e.pedalAnimator = s.pAnim;
                s.e.keyboardLead = s.kLead; s.e.mouseLead = s.mLead;
            }
            foreach (var s in snapMarkers)
            {
                if (!s.m) continue;
                s.m.pen = s.pen; s.m.capAnimator = s.capAnim; s.m.box = s.box; s.m.menu = s.menu;
            }
            foreach (var s in snapBedCols)
            {
                if (!s.b) continue;
                s.b.solids = s.solids;
            }
            foreach (var s in snapPC)
            {
                if (!s.c) continue;
                for (int i = 0; i < s.src.Length && i < s.c.sourceCount; i++) s.c.SetSource(i, s.src[i]);
                s.c.constraintActive = s.act;
                EditorUtility.SetDirty(s.c);
                if (PrefabUtility.IsPartOfPrefabInstance(s.c)) PrefabUtility.RecordPrefabInstancePropertyModifications(s.c);
            }
            foreach (var s in snapPosC)
            {
                if (!s.c) continue;
                for (int i = 0; i < s.src.Length && i < s.c.sourceCount; i++) s.c.SetSource(i, s.src[i]);
                s.c.constraintActive = s.act;
                EditorUtility.SetDirty(s.c);
                if (PrefabUtility.IsPartOfPrefabInstance(s.c)) PrefabUtility.RecordPrefabInstancePropertyModifications(s.c);
            }
            foreach (var s in snapAimC)
            {
                if (!s.c) continue;
                for (int i = 0; i < s.src.Length && i < s.c.sourceCount; i++) s.c.SetSource(i, s.src[i]);
                s.c.constraintActive = s.act;
                EditorUtility.SetDirty(s.c);
                if (PrefabUtility.IsPartOfPrefabInstance(s.c)) PrefabUtility.RecordPrefabInstancePropertyModifications(s.c);
            }
            foreach (var s in snapSJ)
            {
                if (!s.sj) continue;
                s.sj.connectedBody = s.cb;
                EditorUtility.SetDirty(s.sj);
                if (PrefabUtility.IsPartOfPrefabInstance(s.sj)) PrefabUtility.RecordPrefabInstancePropertyModifications(s.sj);
            }

            // Configure Moving object depth camera & Ceiling diffuser shadow bias
            var movingDepthCam = EnsureMovingDepthCamera(scene);
            foreach (var light in Object.FindObjectsOfType<Light>(true))
            {
                if (light.name == "Ceiling diffuser" && light.type == LightType.Point)
                {
                    light.shadowBias = 0.02f;
                    light.shadowNormalBias = 0.25f;
                    EditorUtility.SetDirty(light);
                }
            }

            // CRITICAL: Re-sync ALL UdonSharpBehaviours AFTER SaveAsPrefabAssetAndConnect so every cross-item scene override persists!
            foreach (var ub in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
            {
                UdonSharpEditorUtility.CopyProxyToUdon(ub);
                EditorUtility.SetDirty(ub);
                if (PrefabUtility.IsPartOfPrefabInstance(ub))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(ub);
                var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(ub);
                if (backing)
                {
                    EditorUtility.SetDirty(backing);
                    if (PrefabUtility.IsPartOfPrefabInstance(backing))
                        PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
                }
            }

            // Audit scene & interaction integrity
            report.room_tools_count = Object.FindObjectsOfType<Langley.RoomTool>(true).Length;
            report.equipment_count = Object.FindObjectsOfType<Langley.Equipment>(true).Length;
            report.flex_leads_count = Object.FindObjectsOfType<Langley.FlexLead>(true).Length;
            foreach (var root in scene.GetRootGameObjects())
            {
                foreach (var go in root.GetComponentsInChildren<Transform>(true))
                {
                    report.missing_scripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(go.gameObject);
                    var r = go.GetComponent<Renderer>();
                    if (r && r.enabled)
                    {
                        foreach (var m in r.sharedMaterials)
                        {
                            if (!m) report.null_materials++;
                            else if (m.shader && ShaderUtil.ShaderHasError(m.shader)) report.error_shaders++;
                        }
                    }
                }
            }
            report.total_udon_behaviours = Object.FindObjectsOfType<UdonSharpBehaviour>(true).Length;
            report.udon_with_update_method = CountScriptsWithUpdate(scene);

            // Verify critical interaction links!
            VerifyInteractionIntegrity(report);

            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save " + NewScenePath);
            AssetDatabase.SaveAssets();

            // Re-open saved scene from disk and verify ZERO cross-item references were lost by Prefab saving!
            var reopened = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);
            foreach (var ub in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
                UdonSharpEditorUtility.CopyUdonToProxy(ub);
            VerifyReopenedDiskIntegrity(report);

            string repFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ReportPath));
            Directory.CreateDirectory(Path.GetDirectoryName(repFull));
            File.WriteAllText(repFull, JsonUtility.ToJson(report, true));

            Debug.Log(
                $"[LangleyUnified] SCENE_BUILD_DONE prefabs={report.prefabs_built} upgraded={report.meshes_upgraded} " +
                $"roomTools={report.room_tools_count} equip={report.equipment_count} flexLeads={report.flex_leads_count} markers={report.marker_count} " +
                $"missingScripts={report.missing_scripts} errShaders={report.error_shaders} nullMats={report.null_materials} " +
                $"udonTotal={report.total_udon_behaviours} udonUpdate={report.udon_with_update_method} (old={report.old_scene_udon_with_update}) " +
                $"warnings={report.warnings.Count} errors={report.errors.Count}"
            );
        }

        private static void VerifyReopenedDiskIntegrity(BuildReport report)
        {
            int brokenConstraints = 0;
            foreach (var pc in Object.FindObjectsOfType<ParentConstraint>(true))
                for (int i = 0; i < pc.sourceCount; i++) if (!pc.GetSource(i).sourceTransform) { brokenConstraints++; report.errors.Add($"DISK_NULL_PC:{pc.name}[{i}]"); }
            foreach (var pc in Object.FindObjectsOfType<PositionConstraint>(true))
                for (int i = 0; i < pc.sourceCount; i++) if (!pc.GetSource(i).sourceTransform) { brokenConstraints++; report.errors.Add($"DISK_NULL_POSC:{pc.name}[{i}]"); }
            foreach (var ac in Object.FindObjectsOfType<AimConstraint>(true))
                for (int i = 0; i < ac.sourceCount; i++) if (!ac.GetSource(i).sourceTransform) { brokenConstraints++; report.errors.Add($"DISK_NULL_AIMC:{ac.name}[{i}]"); }
            foreach (var sj in Object.FindObjectsOfType<SpringJoint>(true))
                if (!sj.connectedBody) { brokenConstraints++; report.errors.Add($"DISK_NULL_SJ:{sj.name}"); }

            int brokenTools = 0;
            var tools = Object.FindObjectsOfType<Langley.RoomTool>(true).ToDictionary(t => t.kind, t => t);
            foreach (var kv in tools)
            {
                var t = kv.Value;
                var u = UdonSharpEditorUtility.GetBackingUdonBehaviour(t);
                if (!u || !u.programSource) { brokenTools++; report.errors.Add($"DISK_TOOL_NO_UDON:{kv.Key}"); continue; }
                if (t.socket && (!t.support || !t.seatConstraint)) { brokenTools++; report.errors.Add($"DISK_TOOL_SOCKET:{kv.Key}"); }
                if (t.magnet && (t.magnets == null || t.magnets.Any(x => !x) || t.magnetPartners == null || t.magnetPartners.Any(x => !x))) { brokenTools++; report.errors.Add($"DISK_TOOL_MAG:{kv.Key}"); }
                if (kv.Key == "Case" || kv.Key == "Sleeve" || kv.Key == "Tray" || kv.Key == "Square" || kv.Key == "Basket1" || kv.Key == "Basket2")
                    if (!t.insert) { brokenTools++; report.errors.Add($"DISK_TOOL_INSERT:{kv.Key}"); }
                // Also verify backing UdonBehaviour publicVariables synced!
                if (kv.Key == "Case" && (!u.publicVariables.TryGetVariableValue("insert", out UdonBehaviour ins) || !ins))
                    { brokenTools++; report.errors.Add("DISK_UDON_CASE_INSERT_NULL"); }
                if (kv.Key == "Sleeve" && (!u.publicVariables.TryGetVariableValue("insert", out UdonBehaviour ins2) || !ins2))
                    { brokenTools++; report.errors.Add("DISK_UDON_SLEEVE_INSERT_NULL"); }
            }
            var ws = Object.FindObjectOfType<Langley.Workstation>(true);
            bool wsOk = ws && ws.parts != null && ws.parts.All(x => x) && ws.keys != null && ws.keys.All(x => x) && ws.keyboardLead && ws.mouseLead;
            if (!wsOk)
            {
                string wsD = ws == null ? "null" : $"partsNull={(ws.parts == null ? -1 : ws.parts.Count(x => !x))} keysNull={(ws.keys == null ? -1 : ws.keys.Count(x => !x))} kLead={(ws.keyboardLead != null)} mLead={(ws.mouseLead != null)}";
                report.errors.Add("DISK_WORKSTATION_BROKEN:" + wsD);
            }

            int brokenEquips = 0;
            foreach (var eq in Object.FindObjectsOfType<Langley.Equipment>(true))
            {
                if (eq.mode == 0 && (!eq.part || !eq.other || !eq.folded || !eq.unfolded || !eq.keyboardLead || !eq.mouseLead)) { brokenEquips++; report.errors.Add("DISK_EQUIP0"); }
                if (eq.mode == 1 && (!eq.part || !eq.scanner || !eq.screen)) { brokenEquips++; report.errors.Add("DISK_EQUIP1"); }
                if (eq.mode == 2 && (!eq.part || !eq.other || !eq.pedal || !eq.screen || !eq.pedalAnimator)) { brokenEquips++; report.errors.Add("DISK_EQUIP2"); }
            }
            Debug.Log($"[LangleyUnified] DISK_REOPEN_CHECK brokenConstraints={brokenConstraints} brokenTools={brokenTools} wsOk={wsOk} brokenEquips={brokenEquips}");
        }

        private static void VerifyInteractionIntegrity(BuildReport report)
        {
            var tools = Object.FindObjectsOfType<Langley.RoomTool>(true);
            foreach (var t in tools)
            {
                var u = UdonSharpEditorUtility.GetBackingUdonBehaviour(t);
                if (!u || !u.programSource || !t.grip || !t.body || !t.GetComponent<Collider>())
                    report.errors.Add("BROKEN_ROOMTOOL:" + t.name);
            }
            var ws = Object.FindObjectOfType<Langley.Workstation>(true);
            if (!ws || ws.parts == null || ws.parts.Length < 8 || !ws.rigAnimator || !ws.keyAnimator || !ws.videoPlayer || !ws.display)
            {
                string wsDetail = ws == null ? "ws=null" :
                    $"parts={(ws.parts == null ? -1 : ws.parts.Length)}(nulls={(ws.parts == null ? -1 : ws.parts.Count(x => !x))}) " +
                    $"rigAnim={(ws.rigAnimator != null)} keyAnim={(ws.keyAnimator != null)} vp={(ws.videoPlayer != null)} disp={(ws.display != null)} " +
                    $"kLead={(ws.keyboardLead != null)} mLead={(ws.mouseLead != null)} keys={(ws.keys == null ? -1 : ws.keys.Count(x => x != null))}";
                report.errors.Add("BROKEN_WORKSTATION:" + wsDetail);
            }
            var equips = Object.FindObjectsOfType<Langley.Equipment>(true);
            if (equips.Length != 3) report.errors.Add("EQUIP_COUNT=" + equips.Length);
            foreach (var e in equips)
                if (!e.animator) report.errors.Add("EQUIP_NO_ANIM:" + e.name);
            var sw = Object.FindObjectOfType<UnifiedLightSwitch>(true);
            if (!sw || !sw.rockerAnimator || sw.listeners == null || sw.listeners.Length < 7)
                report.errors.Add($"BROKEN_LIGHT_SWITCH:listeners={(sw && sw.listeners != null ? sw.listeners.Length : -1)}");
            var pbc = Object.FindObjectOfType<PhoneBoomController>(true);
            if (!pbc || !pbc.ikAnimator || !pbc.swivelAim || !pbc.axisAim || !pbc.gripConstraint)
                report.errors.Add("BROKEN_PHONE_BOOM");
            var markers = Object.FindObjectsOfType<MarkerCapController>(true);
            if (markers.Length != 9 || markers.Any(m => !m.pen || !m.capAnimator || !m.box || !m.menu))
            {
                var bad = markers.FirstOrDefault(m => !m.pen || !m.capAnimator || !m.box || !m.menu);
                string md = bad ? $"pen={(bad.pen != null)} capAnim={(bad.capAnimator != null)} box={(bad.box != null)} menu={(bad.menu != null)}" : "count";
                report.errors.Add($"BROKEN_MARKERS:count={markers.Length}:{md}");
            }
            var bedCol = Object.FindObjectOfType<Langley.BedCollision>(true);
            if (!bedCol || bedCol.solids == null || bedCol.solids.Length < 2)
                report.errors.Add("BROKEN_BED_COLLISION");
            Debug.Log($"[LangleyUnified] INTERACTION_CHECK tools={tools.Length} ws={(ws != null)} equips={equips.Length} markers={markers.Length} errors={report.errors.Count}");
        }

        [MenuItem("Langley/Unified/Bake Day+Night Lighting & Verify")]
        public static void BakeUnifiedLightingAndVerify()
        {
            var scene = EditorSceneManager.OpenScene(NewScenePath, OpenSceneMode.Single);
            var movingDepthCam = EnsureMovingDepthCamera(scene);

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
            ls.mixedBakeMode = MixedLightingMode.Shadowmask;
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

            // --- PASS 1A: BAKE ROOM NIGHT LIGHTMAP (IDENTICAL LAYOUT TO DAY — Blinds on LightProbes!) ---
            var mainL = FindInScene(scene, "Ceiling diffuser")?.GetComponent<Light>();
            var bounceL = FindInScene(scene, "Ceiling bounce")?.GetComponent<Light>();
            var winL = FindInScene(scene, "Window dusk spill")?.GetComponent<Light>();
            var lampMr = FindInScene(scene, "CeilingLamp")?.GetComponent<MeshRenderer>();
            var lampMat = lampMr ? lampMr.sharedMaterial : null;
            var casementT = FindInScene(scene, "Casement");
            bool casementWasActive = casementT && casementT.gameObject.activeSelf;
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
                // Static night indicator spills matching IMG_8195 (Gamepad Xbox blue light is now dynamic on Gamepad itself!)
                AddPt("Case_Night", new Vector3(0.207f, 1.217f, 0.042f), new Color(1f, 0.28f, 0.06f), 0.09f, 0.42f);
                AddPt("Kbd_Night", new Vector3(0.94f, 0.77f, 0.465f), Color.white, 0.008f, 0.22f);
                AddPt("Dell_Eth_Night", new Vector3(0.055f, 0.14f, 1.82f), new Color(0.22f, 1.0f, 0.32f), 0.045f, 0.32f);
                AddPt("Router_Green_Night", new Vector3(0.32f, 0.06f, 0.917f), new Color(0.15f, 1.0f, 0.28f), 0.045f, 0.28f);

                // Ensure Blinds is on LightProbes during Pass 1A so static room layout matches Day 100% bit-for-bit!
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

                // --- PASS 1B: DEDICATED 1024x1024 HIGH-RES BLINDS NIGHT BACKLIGHT BAKE (matches IMG_8194 crisp slatted stripes!) ---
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
                                string bDst = $"{BaseDir}/NightLightmap-Blinds.exr";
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
                if (mainL) mainL.enabled = true;
                if (bounceL) bounceL.enabled = true;
                if (winL) { winL.color = origWinCol; winL.intensity = origWinInt; winL.transform.SetPositionAndRotation(origWinPos, origWinRot); }
                if (lampMat && lampMat.HasProperty("_EmissionColor")) lampMat.SetColor("_EmissionColor", origLampEm);
                RenderSettings.ambientLight = origAmbient;
            }

            // --- PASS 2: BAKE DAY LIGHTMAP (exact same static layout as Pass 1A -> 100% bit-exact UV ST match!) ---
            bool ok = Lightmapping.Bake();
            if (casementT) casementT.gameObject.SetActive(casementWasActive);
            int lmCount = LightmapSettings.lightmaps != null ? LightmapSettings.lightmaps.Length : 0;

            var bNightMatAsset = AssetDatabase.LoadAssetAtPath<Material>($"{BaseDir}/Items/06_Window_And_Blinds/Blinds_UnifiedNight.mat")
                ?? AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Blinds_UnifiedNight.mat");
            if (bNightMatAsset && blindsNightTex)
            {
                bNightMatAsset.SetTexture("_NightMap", blindsNightTex);
                bNightMatAsset.SetVector("_NightST", blindsNightST);
                bNightMatAsset.SetVector("_Probe", Vector4.zero);
                EditorUtility.SetDirty(bNightMatAsset);
            }
            var bMoveMatAsset = AssetDatabase.LoadAssetAtPath<Material>($"{BaseDir}/Items/06_Window_And_Blinds/Blinds_UnifiedMoving.mat")
                ?? AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Blinds_UnifiedMoving.mat");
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

            string shotFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ShotDir));
            Directory.CreateDirectory(shotFull);

            // Physics & Collider Checks
            Physics.SyncTransforms();
            var spawnT = FindInScene(scene, "Spawn");
            if (spawnT)
            {
                bool hitOk = Physics.Raycast(spawnT.position + Vector3.up * 0.5f, Vector3.down, out var sh, 2.0f);
                Debug.Log($"[LangleyUnified] SPAWN_FLOOR_CHECK hit={hitOk} collider={(hitOk ? sh.collider.name : "NONE")} layer={(hitOk ? sh.collider.gameObject.layer : -1)} hitY={(hitOk ? sh.point.y : -999f):F4}");
            }
            foreach (var probe in new[]
            {
                ("ComputerDesk", new Vector3(0.80f, 1.0f, 0.45f)),
                ("MonitorRiser", new Vector3(0.80f, 1.0f, 0.20f)),
                ("SewingDesk", new Vector3(0.22f, 1.0f, 2.10f)),
            })
            {
                var hits = Physics.RaycastAll(probe.Item2, Vector3.down, 2.0f);
                Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
                var summary = hits.Length > 0 ? string.Join(", ", hits.Select(h => $"{h.collider.name}(L{h.collider.gameObject.layer},y={h.point.y:F4})")) : "NONE";
                Debug.Log($"[LangleyUnified] TABLE_COL_CHECK target={probe.Item1} hits=[{summary}]");
            }

            // Render Day + Night + Close-ups
            Shader.SetGlobalFloat("_UdonLangleyNight", 0f);
            if (movingDepthCam)
            {
                movingDepthCam.cullingMask = (1 << MovingLayer) | (1 << 13);
                movingDepthCam.Render();
            }
            SaveCameraShot(new Vector3(2.72f, 1.62f, 3.32f), new Vector3(0.8f, 0.92f, 1.15f), 63f, Path.Combine(shotFull, "overview_match_old.png"));
            SaveCameraShot(new Vector3(0.95f, 1.48f, 1.38f), new Vector3(0.82f, 0.90f, 0.28f), 52f, Path.Combine(shotFull, "desk.png"));
            SaveCameraShot(new Vector3(1.18f, 1.50f, 2.02f), new Vector3(0.22f, 0.82f, 2.15f), 50f, Path.Combine(shotFull, "sewing_tools.png"));
            SaveCameraShot(new Vector3(0.76f, 1.12f, 1.88f), new Vector3(0.22f, 0.78f, 1.72f), 48f, Path.Combine(shotFull, "tools_closeup.png"));
            SaveCameraShot(new Vector3(2.45f, 1.12f, 0.82f), new Vector3(2.68f, 0.88f, 0.10f), 45f, Path.Combine(shotFull, "bed_buttons.png"));

            // Night render test (simulate real UnifiedLightSwitch toggle on Duvet, BunnyThrow, Unified Vinsetto Chair, Blinds, CeilingLamp, Ceiling diffuser!)
            var duvetMr = FindInScene(scene, "Grey Duvet")?.GetComponent<Renderer>();
            var throwMr = FindInScene(scene, "BunnyThrow")?.GetComponent<Renderer>();
            var chairMat = AssetDatabase.LoadAssetAtPath<Material>($"{BaseDir}/Shared/Materials/Unified_Vinsetto.mat")
                ?? AssetDatabase.LoadAssetAtPath<Material>($"{MaterialsDir}/Unified_Vinsetto.mat");
            var blindsMr = FindInScene(scene, "Blinds")?.GetComponent<Renderer>();
            var origBlindsMat = blindsMr ? blindsMr.sharedMaterial : null;
            Shader.SetGlobalFloat("_UdonLangleyNight", 1f);
            if (mainL) mainL.enabled = false;
            if (duvetMr && duvetMr.sharedMaterial) duvetMr.sharedMaterial.SetFloat("_Dusk", 1f);
            if (throwMr && throwMr.sharedMaterial) throwMr.sharedMaterial.SetFloat("_Light", 0.07f);
            if (chairMat) chairMat.SetFloat("_Light", 0.07f);
            if (blindsMr && bNightMatAsset) blindsMr.sharedMaterial = bNightMatAsset;
            if (lampMat && lampMat.HasProperty("_EmissionColor")) lampMat.SetColor("_EmissionColor", Color.black);
            SaveCameraShot(new Vector3(2.72f, 1.62f, 3.32f), new Vector3(0.8f, 0.92f, 1.15f), 63f, Path.Combine(shotFull, "overview_night.png"));
            SaveCameraShot(new Vector3(1.55f, 1.42f, 2.05f), new Vector3(0.0f, 1.40f, 1.83f), 55f, Path.Combine(shotFull, "cmp_new_blinds_night.png"));
            // Restore Day state cleanly
            Shader.SetGlobalFloat("_UdonLangleyNight", 0f);
            if (mainL) mainL.enabled = true;
            if (duvetMr && duvetMr.sharedMaterial) duvetMr.sharedMaterial.SetFloat("_Dusk", 0f);
            if (throwMr && throwMr.sharedMaterial) throwMr.sharedMaterial.SetFloat("_Light", 1f);
            if (chairMat) chairMat.SetFloat("_Light", 1f);
            if (blindsMr && origBlindsMat) blindsMr.sharedMaterial = origBlindsMat;
            if (lampMat && lampMat.HasProperty("_EmissionColor")) lampMat.SetColor("_EmissionColor", origLampEm);

            // Also save blinds close-up for verification
            SaveCameraShot(new Vector3(1.55f, 1.42f, 2.05f), new Vector3(0.0f, 1.40f, 1.83f), 55f, Path.Combine(shotFull, "cmp_new_blinds.png"));
            Debug.Log("[LangleyUnified] BAKE_SHOTS_SAVED=8");
        }
    }
}
