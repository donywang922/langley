using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

namespace Langley.Unified.Editor
{
    public static class LangleyMaterialBuilder
    {
        private const string BaseDir = "Assets/LangleyUnified";
        private const string ManifestPath = BaseDir + "/manifest.json";
        private const string MaterialsDir = BaseDir + "/Materials";
        private const string DetailDir = BaseDir + "/Textures/Detail";
        private const string MovingDepthPath = "Assets/Langley/Assembly/MovingDepth.renderTexture";
        private const string ReportPath = "../.work/unity_pipeline/unity_verify_report.json";

        private static readonly HashSet<string> ReceiverAssets = new HashSet<string>
        {
            "v01_Bed", "v02_Doormat", "v03_Room", "v06_Cabinet", "v07_ComputerDesk",
            "m58", "m56", "m05", "m34", "m35", "m36"
        };

        private static readonly HashSet<string> StrongReceiverAssets = new HashSet<string>
        {
            "v07_ComputerDesk", "m58", "m56"
        };

        private static readonly HashSet<string> StaticLightmappedAssets = new HashSet<string>
        {
            "v01_Bed", "v02_Doormat", "v03_Room", "v06_Cabinet", "v07_ComputerDesk",
            "m58", "m56", "m04", "m05", "m34", "m35", "m36", "m49",
            "v04_Acer_SA240Y", "v05_ASUS_VG279Q3A"
        };

        private static readonly (string hue, Color color)[] MarkerInks =
        {
            ("Coral",  new Color32(224, 38,  51,  255)),
            ("Orange", new Color32(247, 109, 25,  255)),
            ("Gold",   new Color32(250, 202, 24,  255)),
            ("Green",  new Color32(36,  168, 81,  255)),
            ("Cyan",   new Color32(9,   180, 196, 255)),
            ("Blue",   new Color32(40,  86,  228, 255)),
            ("Violet", new Color32(143, 65,  206, 255)),
            ("Black",  new Color32(27,  26,  32,  255)),
            ("White",  new Color32(246, 245, 236, 255)),
        };

        [Serializable]
        private class Manifest
        {
            public int version;
            public int total_assets;
            public int unique_textures;
            public int total_texture_refs;
            public int dedup_hits;
            public List<AssetEntry> assets;
        }

        [Serializable]
        private class AssetEntry
        {
            public string asset_id;
            public string category;
            public string source_blend;
            public string fbx_path;
            public long fbx_bytes;
            public List<ObjEntry> objects;
            public List<MatEntry> materials;
        }

        [Serializable]
        private class ObjEntry
        {
            public string name;
            public string mesh_name;
            public int verts;
            public int polys;
            public int tris;
            public List<string> shape_keys;
            public SurfStats surface_stats;
        }

        [Serializable]
        private class SurfStats
        {
            public float r_min, r_max, g_min, g_max, b_max, a_max;
            public bool has_sb, has_sa;
        }

        [Serializable]
        private class MatEntry
        {
            public string name;
            public bool has_base_map;
            public string base_map_path;
            public bool multiply_vertex_color;
            public bool is_tintable;
            public float[] base_color;
            public bool has_normal_map;
            public string normal_map_path;
            public float normal_strength;
            public bool has_emission_map;
            public string emission_map_path;
            public float[] emission_color;
            public float emission_strength;
            public bool is_transparent;
            public float alpha;
            public float ior;
            public float roughness_default;
            public float metallic_default;
            public bool is_keyboard_rgb;
            public bool has_surface_b;
            public string detail_profile;
        }

        [Serializable]
        private class VerifyReport
        {
            public int total_assets;
            public int assets_ok;
            public int assets_failed;
            public int total_meshes_checked;
            public int materials_created;
            public bool shader_opaque_supported;
            public bool shader_opaque_has_error;
            public bool shader_trans_supported;
            public bool shader_trans_has_error;
            public bool m53_has_open_blendshape;
            public List<string> errors = new List<string>();
            public List<AssetAudit> audits = new List<AssetAudit>();
        }

        [Serializable]
        private class AssetAudit
        {
            public string asset_id;
            public string source_blend;
            public int mesh_count;
            public bool ok;
            public List<MeshAudit> meshes = new List<MeshAudit>();
        }

        [Serializable]
        private class MeshAudit
        {
            public string name;
            public int verts;
            public int tris;
            public bool has_uv0;
            public bool has_uv1_lightmap;
            public bool has_uv3_vec4;
            public bool has_color;
            public int blendshapes;
            public float uv3_r_min, uv3_r_max, uv3_g_max, uv3_b_max, uv3_a_max;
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

        private static void SetKeyword(Material mat, string kw, string prop, bool on)
        {
            mat.SetFloat(prop, on ? 1f : 0f);
            if (on) mat.EnableKeyword(kw);
            else mat.DisableKeyword(kw);
        }

        private static Texture2D LoadDetail(string name) =>
            AssetDatabase.LoadAssetAtPath<Texture2D>($"{DetailDir}/{name}");

        private static void ApplyDetailProfile(Material mat, string profile, bool transparent)
        {
            if (string.IsNullOrEmpty(profile) || profile == "none")
            {
                SetKeyword(mat, "_USE_DETAIL", "_UseDetail", false);
                return;
            }

            if (profile == "hexdot_glass")
            {
                var dn = LoadDetail("HexDot_Normal.png");
                var dr = LoadDetail("HexDot_Roughness.png");
                if (dn) mat.SetTexture("_DetailNormalMap", dn);
                if (transparent && dr) mat.SetTexture("_DetailRoughnessMap", dr);
                mat.SetFloat("_DetailMode", 0f);
                mat.SetFloat("_DetailScale", 140f);
                mat.SetFloat("_DetailNormalScale", 0.15f);
                mat.SetFloat("_DetailFadeStart", 0.30f);
                mat.SetFloat("_DetailFadeEnd", 0.95f);
                SetKeyword(mat, "_USE_DETAIL", "_UseDetail", dn != null);
                return;
            }

            if (transparent)
            {
                SetKeyword(mat, "_USE_DETAIL", "_UseDetail", false);
                return;
            }

            switch (profile)
            {
                case "fdm_facedown":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_FDM_Normal.png"));
                    mat.SetFloat("_DetailMode", 2f);
                    mat.SetVector("_PrintAxis", new Vector4(0f, 0f, 1f, 0f)); // Blender Y -> Unity Z after axis conversion
                    mat.SetFloat("_DetailScale", 160f);
                    mat.SetFloat("_DetailNormalScale", 0.22f);
                    mat.SetFloat("_DetailRoughnessBias", 0.02f);
                    mat.SetFloat("_DetailFadeStart", 0.30f);
                    mat.SetFloat("_DetailFadeEnd", 0.95f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                case "fdm_vertical":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_FDM_Normal.png"));
                    mat.SetFloat("_DetailMode", 2f);
                    mat.SetVector("_PrintAxis", new Vector4(0f, 1f, 0f, 0f)); // Blender Z -> Unity Y after axis conversion
                    mat.SetFloat("_DetailScale", 160f);
                    mat.SetFloat("_DetailNormalScale", 0.22f);
                    mat.SetFloat("_DetailRoughnessBias", 0.02f);
                    mat.SetFloat("_DetailFadeStart", 0.30f);
                    mat.SetFloat("_DetailFadeEnd", 0.95f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                case "fabric":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_Fabric_Normal.png"));
                    mat.SetFloat("_DetailMode", 1f);
                    mat.SetFloat("_DetailScale", 64f);
                    mat.SetFloat("_DetailNormalScale", 0.18f);
                    mat.SetFloat("_DetailRoughnessBias", 0.04f);
                    mat.SetFloat("_DetailFadeStart", 0.35f);
                    mat.SetFloat("_DetailFadeEnd", 1.15f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                case "leather":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_Leather_Normal.png"));
                    mat.SetFloat("_DetailMode", 1f);
                    mat.SetFloat("_DetailScale", 85f);
                    mat.SetFloat("_DetailNormalScale", 0.16f);
                    mat.SetFloat("_DetailRoughnessBias", 0.03f);
                    mat.SetFloat("_DetailFadeStart", 0.35f);
                    mat.SetFloat("_DetailFadeEnd", 1.15f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                case "sandblast":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_Sandblast_Normal.png"));
                    mat.SetFloat("_DetailMode", 1f);
                    mat.SetFloat("_DetailScale", 110f);
                    mat.SetFloat("_DetailNormalScale", 0.14f);
                    mat.SetFloat("_DetailRoughnessBias", 0.02f);
                    mat.SetFloat("_DetailFadeStart", 0.25f);
                    mat.SetFloat("_DetailFadeEnd", 0.85f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                case "felt":
                    mat.SetTexture("_DetailNormalMap", LoadDetail("Detail_Felt_Normal.png"));
                    mat.SetFloat("_DetailMode", 1f);
                    mat.SetFloat("_DetailScale", 120f);
                    mat.SetFloat("_DetailNormalScale", 0.15f);
                    mat.SetFloat("_DetailRoughnessBias", 0.05f);
                    mat.SetFloat("_DetailFadeStart", 0.20f);
                    mat.SetFloat("_DetailFadeEnd", 0.70f);
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", true);
                    break;
                default:
                    SetKeyword(mat, "_USE_DETAIL", "_UseDetail", false);
                    break;
            }
        }

        private static Material CreateOrUpdateMaterial(string path, Shader shader)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (!mat)
            {
                mat = new Material(shader);
                mat.enableInstancing = true;
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
                mat.enableInstancing = true;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        [MenuItem("Langley/Unified/Build All Materials & Verify Imports")]
        public static void BuildAndVerify()
        {
            EnsureFolder(MaterialsDir);
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Ensure detail textures use trilinear filtering, mipmaps, and high anisotropy to prevent moiré
            if (AssetDatabase.IsValidFolder(DetailDir))
            {
                string detailFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", DetailDir));
                foreach (var fp in Directory.GetFiles(detailFull, "*.png"))
                {
                    string relPath = $"{DetailDir}/{Path.GetFileName(fp)}";
                    var ti = AssetImporter.GetAtPath(relPath) as TextureImporter;
                    if (ti != null && (ti.filterMode != FilterMode.Trilinear || ti.anisoLevel < 8 || !ti.mipmapEnabled))
                    {
                        ti.filterMode = FilterMode.Trilinear;
                        ti.anisoLevel = 8;
                        ti.mipmapEnabled = true;
                        ti.SaveAndReimport();
                    }
                }
            }

            var opaqueShader = Shader.Find("Langley/Unified");
            var transShader = Shader.Find("Langley/UnifiedTransparent");
            if (!opaqueShader || !transShader)
                throw new InvalidOperationException($"Missing unified shaders! opaque={opaqueShader} trans={transShader}");

            var report = new VerifyReport
            {
                shader_opaque_supported = opaqueShader.isSupported,
                shader_opaque_has_error = ShaderUtil.ShaderHasError(opaqueShader),
                shader_trans_supported = transShader.isSupported,
                shader_trans_has_error = ShaderUtil.ShaderHasError(transShader),
            };

            if (report.shader_opaque_has_error)
                report.errors.Add("SHADER_ERROR:Langley/Unified");
            if (report.shader_trans_has_error)
                report.errors.Add("SHADER_ERROR:Langley/UnifiedTransparent");

            string json = File.ReadAllText(ManifestPath);
            var manifest = JsonUtility.FromJson<Manifest>(json);
            report.total_assets = manifest.assets.Count;

            var movingDepthRt = AssetDatabase.LoadAssetAtPath<RenderTexture>(MovingDepthPath);
            if (!movingDepthRt)
                Debug.LogWarning($"[LangleyUnified] MovingDepth RenderTexture not found at {MovingDepthPath}");

            int matsCreated = 0;

            foreach (var asset in manifest.assets)
            {
                // 1. Build/update materials from manifest
                if (asset.materials != null)
                {
                    foreach (var me in asset.materials)
                    {
                        string matPath = $"{MaterialsDir}/{asset.asset_id}_{Sanitize(me.name)}.mat";
                        var shader = me.is_transparent ? transShader : opaqueShader;
                        var mat = CreateOrUpdateMaterial(matPath, shader);
                        matsCreated++;

                        if (me.has_base_map && !string.IsNullOrEmpty(me.base_map_path))
                        {
                            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(me.base_map_path);
                            mat.SetTexture("_BaseMap", tex);
                            SetKeyword(mat, "_USE_BASEMAP", "_UseBaseMap", tex != null);
                        }
                        else
                        {
                            SetKeyword(mat, "_USE_BASEMAP", "_UseBaseMap", false);
                        }

                        if (!me.is_transparent)
                        {
                            SetKeyword(mat, "_MULTIPLY_VERTEX_COLOR", "_MultiplyVertexColor", me.multiply_vertex_color);
                        }

                        if (me.base_color != null && me.base_color.Length >= 3)
                        {
                            // Keep tint white when vertex color drives albedo
                            mat.SetColor("_Color", Color.white);
                        }
                        else
                        {
                            mat.SetColor("_Color", Color.white);
                        }

                        SetKeyword(mat, "_USE_MASKMAP", "_UseMaskMap", false);

                        if (me.has_normal_map && !string.IsNullOrEmpty(me.normal_map_path))
                        {
                            var ntex = AssetDatabase.LoadAssetAtPath<Texture2D>(me.normal_map_path);
                            mat.SetTexture("_BumpMap", ntex);
                            mat.SetFloat("_BumpScale", me.normal_strength > 0 ? me.normal_strength : 1f);
                            SetKeyword(mat, "_USE_NORMALMAP", "_UseNormalMap", ntex != null);
                        }
                        else
                        {
                            SetKeyword(mat, "_USE_NORMALMAP", "_UseNormalMap", false);
                        }

                        if (!me.is_transparent)
                        {
                            if (me.has_emission_map && !string.IsNullOrEmpty(me.emission_map_path))
                            {
                                var etex = AssetDatabase.LoadAssetAtPath<Texture2D>(me.emission_map_path);
                                mat.SetTexture("_EmissionMap", etex);
                                float s = me.emission_strength > 0 ? me.emission_strength : 1f;
                                mat.SetColor("_EmissionColor", new Color(s, s, s, 1f));
                                SetKeyword(mat, "_USE_EMISSIONMAP", "_UseEmissionMap", etex != null);
                                SetKeyword(mat, "_USE_VERTEX_EMISSION_MASK", "_UseVertexEmissionMask", false);
                                SetKeyword(mat, "_KEYBOARD_RGB", "_KeyboardRGB", me.is_keyboard_rgb);
                            }
                            else if (me.emission_strength > 0.01f && me.emission_color != null && me.emission_color.Length >= 3)
                            {
                                float s = me.emission_strength;
                                mat.SetColor("_EmissionColor", new Color(me.emission_color[0] * s, me.emission_color[1] * s, me.emission_color[2] * s, 1f));
                                SetKeyword(mat, "_USE_EMISSIONMAP", "_UseEmissionMap", false);
                                SetKeyword(mat, "_USE_VERTEX_EMISSION_MASK", "_UseVertexEmissionMask", true);
                                SetKeyword(mat, "_KEYBOARD_RGB", "_KeyboardRGB", false);
                            }
                            else
                            {
                                SetKeyword(mat, "_USE_EMISSIONMAP", "_UseEmissionMap", false);
                                SetKeyword(mat, "_USE_VERTEX_EMISSION_MASK", "_UseVertexEmissionMask", false);
                                SetKeyword(mat, "_KEYBOARD_RGB", "_KeyboardRGB", false);
                            }
                        }
                        else
                        {
                            mat.SetFloat("_Alpha", Mathf.Clamp01(me.alpha > 0.01f ? me.alpha : 0.25f));
                            mat.SetFloat("_IOR", me.ior > 1f ? me.ior : 1.49f);
                        }

                        string effectiveProfile = me.detail_profile;
                        if (asset.asset_id == "m17")
                        {
                            effectiveProfile = me.name == "NEIKO_01902_Body_Material" && !me.is_transparent
                                ? "sandblast"
                                : "none";
                        }
                        else if ((asset.asset_id == "m38" || asset.asset_id == "m39" || asset.asset_id == "m40") && me.name.Contains("Thread"))
                        {
                            effectiveProfile = "fabric";
                        }
                        ApplyDetailProfile(mat, effectiveProfile, me.is_transparent);

                        if (!me.is_transparent)
                        {
                            mat.SetFloat("_AOStrength", StaticLightmappedAssets.Contains(asset.asset_id) ? 0.0f : 0.75f);

                            if (asset.asset_id == "v03_Room" && me.name == "CeilingLampSurface")
                            {
                                mat.SetColor("_EmissionColor", new Color(0.98f, 0.985f, 1.0f, 1.0f) * 1.15f);
                                mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
                            }

                            bool recvMoving = movingDepthRt != null
                                && ReceiverAssets.Contains(asset.asset_id)
                                && !me.name.Contains("Ceiling")
                                && !me.name.Contains("WindowNight");
                            SetKeyword(mat, "_RECEIVE_MOVING", "_ReceiveMoving", recvMoving);
                            if (recvMoving)
                            {
                                mat.SetTexture("_MovingDepth", movingDepthRt);
                                mat.SetFloat("_MovingShadowStrength", StrongReceiverAssets.Contains(asset.asset_id) ? 0.45f : 0.38f);
                            }
                        }
                    }
                }

                // 2. Verify imported FBX geometry & attributes
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(asset.fbx_path);
                var audit = new AssetAudit
                {
                    asset_id = asset.asset_id,
                    source_blend = asset.source_blend,
                    ok = true,
                };

                if (!go)
                {
                    audit.ok = false;
                    report.errors.Add($"MISSING_FBX:{asset.asset_id}:{asset.fbx_path}");
                    report.audits.Add(audit);
                    report.assets_failed++;
                    continue;
                }

                var meshSet = new HashSet<Mesh>();
                var meshes = new List<Mesh>();
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh && meshSet.Add(mf.sharedMesh)) meshes.Add(mf.sharedMesh);
                foreach (var smr in go.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (smr.sharedMesh && meshSet.Add(smr.sharedMesh)) meshes.Add(smr.sharedMesh);

                audit.mesh_count = meshes.Count;
                if (meshes.Count == 0)
                {
                    audit.ok = false;
                    report.errors.Add($"NO_MESHES:{asset.asset_id}");
                }

                foreach (var m in meshes)
                {
                    report.total_meshes_checked++;
                    var uv0 = new List<Vector2>();
                    var uv1 = new List<Vector2>();
                    var uv3 = new List<Vector4>();
                    m.GetUVs(0, uv0);
                    m.GetUVs(1, uv1);
                    m.GetUVs(3, uv3);
                    var cols = m.colors32;

                    var ma = new MeshAudit
                    {
                        name = m.name,
                        verts = m.vertexCount,
                        tris = (int)(m.GetIndexCount(0) / 3),
                        has_uv0 = uv0.Count == m.vertexCount,
                        has_uv1_lightmap = uv1.Count == m.vertexCount,
                        has_uv3_vec4 = uv3.Count == m.vertexCount,
                        has_color = cols != null && cols.Length == m.vertexCount,
                        blendshapes = m.blendShapeCount,
                    };

                    if (ma.has_uv3_vec4 && uv3.Count > 0)
                    {
                        float rMin = 9f, rMax = -9f, gMax = -9f, bMax = -9f, aMax = -9f;
                        for (int i = 0; i < uv3.Count; i++)
                        {
                            var v = uv3[i];
                            if (v.x < rMin) rMin = v.x;
                            if (v.x > rMax) rMax = v.x;
                            if (v.y > gMax) gMax = v.y;
                            if (v.z > bMax) bMax = v.z;
                            if (v.w > aMax) aMax = v.w;
                        }
                        ma.uv3_r_min = rMin;
                        ma.uv3_r_max = rMax;
                        ma.uv3_g_max = gMax;
                        ma.uv3_b_max = bMax;
                        ma.uv3_a_max = aMax;
                    }

                    if (!ma.has_uv0) { audit.ok = false; report.errors.Add($"NO_UV0:{asset.asset_id}:{m.name}"); }
                    if (!ma.has_uv1_lightmap) { audit.ok = false; report.errors.Add($"NO_UV1_LM:{asset.asset_id}:{m.name}"); }
                    if (!ma.has_uv3_vec4) { audit.ok = false; report.errors.Add($"NO_UV3_4D:{asset.asset_id}:{m.name}"); }
                    if (!ma.has_color) { audit.ok = false; report.errors.Add($"NO_COLOR:{asset.asset_id}:{m.name}"); }

                    if (asset.asset_id == "m53")
                    {
                        for (int bi = 0; bi < m.blendShapeCount; bi++)
                            if (m.GetBlendShapeName(bi).IndexOf("Open", StringComparison.OrdinalIgnoreCase) >= 0)
                                report.m53_has_open_blendshape = true;
                    }

                    audit.meshes.Add(ma);
                }

                if (audit.ok) report.assets_ok++;
                else report.assets_failed++;
                report.audits.Add(audit);
            }

            // 3. Create 9 lightweight QvPen marker tint materials + 1 instanced shared material
            var instMat = CreateOrUpdateMaterial($"{MaterialsDir}/GN7100_Tint_Instanced.mat", opaqueShader);
            SetKeyword(instMat, "_USE_BASEMAP", "_UseBaseMap", false);
            SetKeyword(instMat, "_USE_MASKMAP", "_UseMaskMap", false);
            SetKeyword(instMat, "_USE_NORMALMAP", "_UseNormalMap", false);
            SetKeyword(instMat, "_USE_EMISSIONMAP", "_UseEmissionMap", false);
            SetKeyword(instMat, "_USE_VERTEX_EMISSION_MASK", "_UseVertexEmissionMask", false);
            SetKeyword(instMat, "_KEYBOARD_RGB", "_KeyboardRGB", false);
            ApplyDetailProfile(instMat, "felt", false);
            instMat.SetColor("_Color", Color.white);
            matsCreated++;

            foreach (var (hue, col) in MarkerInks)
            {
                var tm = CreateOrUpdateMaterial($"{MaterialsDir}/GN7100_Tint_{hue}.mat", opaqueShader);
                SetKeyword(tm, "_USE_BASEMAP", "_UseBaseMap", false);
                SetKeyword(tm, "_USE_MASKMAP", "_UseMaskMap", false);
                SetKeyword(tm, "_USE_NORMALMAP", "_UseNormalMap", false);
                SetKeyword(tm, "_USE_EMISSIONMAP", "_UseEmissionMap", false);
                SetKeyword(tm, "_USE_VERTEX_EMISSION_MASK", "_UseVertexEmissionMask", false);
                SetKeyword(tm, "_KEYBOARD_RGB", "_KeyboardRGB", false);
                ApplyDetailProfile(tm, "felt", false);
                tm.SetColor("_Color", col);
                matsCreated++;
            }

            report.materials_created = matsCreated;
            if (!report.m53_has_open_blendshape)
                report.errors.Add("MISSING_M53_OPEN_BLENDSHAPE");

            AssetDatabase.SaveAssets();

            string outFull = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ReportPath));
            Directory.CreateDirectory(Path.GetDirectoryName(outFull));
            File.WriteAllText(outFull, JsonUtility.ToJson(report, true));

            Debug.Log(
                $"[LangleyUnified] VERIFY_DONE assets={report.total_assets} ok={report.assets_ok} failed={report.assets_failed} " +
                $"meshes={report.total_meshes_checked} mats={report.materials_created} " +
                $"opaqueErr={report.shader_opaque_has_error} transErr={report.shader_trans_has_error} " +
                $"m53Open={report.m53_has_open_blendshape} errors={report.errors.Count}"
            );
        }
    }
}
