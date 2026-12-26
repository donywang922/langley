using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Langley.Unified.Editor
{
    /// <summary>
    /// Scoped strictly to Assets/LangleyUnified/.
    /// - Packs FBX temporary UV2 (_SurfRG) + UV3 (_SurfBA) into 4D Mesh UV3 (TEXCOORD3):
    ///   UV3.x = Roughness, UV3.y = Metallic, UV3.z = DetailMask (Surface.B), UV3.w = EmissionMask (Surface.A).
    /// - Clears temporary UV2 channel so Unity keeps UV0 (texture), UV1 (Lightmap UV2), and 4D UV3 clean.
    /// - Preserves BlendShapes strictly on m53 (ceramic reverse tweezers).
    /// </summary>
    internal sealed class LangleyUnifiedImporter : AssetPostprocessor
    {
        private const string ModelsPrefix = "Assets/LangleyUnified/Models/";
        private const string TexturesPrefix = "Assets/LangleyUnified/Textures/";
        private const string DetailPrefix = "Assets/LangleyUnified/Textures/Detail/";

        private static bool IsUnifiedModelPath(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            if (path.StartsWith(ModelsPrefix, StringComparison.Ordinal)) return true;
            if (path.StartsWith("Assets/LangleyUnified/Items/", StringComparison.Ordinal) &&
                (path.EndsWith("/m02.fbx", StringComparison.OrdinalIgnoreCase) ||
                 path.EndsWith("/m25.fbx", StringComparison.OrdinalIgnoreCase) ||
                 path.EndsWith("/m52.fbx", StringComparison.OrdinalIgnoreCase)))
                return true;
            return false;
        }

        public override uint GetVersion() => 2;

        private void OnPreprocessModel()
        {
            if (!IsUnifiedModelPath(assetPath))
                return;

            var model = (ModelImporter)assetImporter;
            model.globalScale = 1f;
            model.useFileScale = true;
            model.bakeAxisConversion = true;
            model.importCameras = false;
            model.importLights = false;
            model.importAnimation = false;
            model.importBlendShapes = assetPath.IndexOf("/m53.fbx", StringComparison.OrdinalIgnoreCase) >= 0
                                   || assetPath.IndexOf("/m53_", StringComparison.OrdinalIgnoreCase) >= 0;
            model.generateSecondaryUV = true;
            model.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
            // ImportStandard preserves exact FBX material slot names so submeshes map 1:1 to unified materials!
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            model.isReadable = false;
            // Off preserves full float precision on 4D UV3 Surface attributes.
            model.meshCompression = ModelImporterMeshCompression.Off;
        }

        private Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            if (!IsUnifiedModelPath(assetPath) || material == null)
                return null;
            string assetId = Path.GetFileNameWithoutExtension(assetPath);
            string san = System.Text.RegularExpressions.Regex.Replace(material.name, @"[^A-Za-z0-9_.-]+", "_").Trim('_', '.', '-');
            if (string.IsNullOrEmpty(san)) san = "mat";
            string dir = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string localMatPath = $"{dir}/{assetId}_{san}.mat";
            var unified = AssetDatabase.LoadAssetAtPath<Material>(localMatPath);
            if (unified) return unified;
            string matPath = $"Assets/LangleyUnified/Materials/{assetId}_{san}.mat";
            unified = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            return unified ? unified : null;
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (!IsUnifiedModelPath(assetPath))
                return;

            var processed = new HashSet<Mesh>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
                PackSurfaceUV3(mf.sharedMesh, processed);
            foreach (var smr in model.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                PackSurfaceUV3(smr.sharedMesh, processed);
        }

        private static void PackSurfaceUV3(Mesh mesh, HashSet<Mesh> processed)
        {
            if (!mesh || !processed.Add(mesh))
                return;

            int vCount = mesh.vertexCount;
            if (vCount <= 0)
                return;

            var rg = new List<Vector2>(vCount);
            var ba = new List<Vector2>(vCount);
            mesh.GetUVs(2, rg);
            mesh.GetUVs(3, ba);

            if (rg.Count == vCount && ba.Count == vCount)
            {
                var surf4 = new List<Vector4>(vCount);
                for (int i = 0; i < vCount; i++)
                    surf4.Add(new Vector4(rg[i].x, rg[i].y, ba[i].x, ba[i].y));

                mesh.SetUVs(3, surf4);
                mesh.SetUVs(2, (List<Vector2>)null);
            }
            else if (rg.Count > 0 || ba.Count > 0)
            {
                Debug.LogWarning($"[LangleyUnified] Unexpected UV2/UV3 counts on mesh '{mesh.name}' (v={vCount}, uv2={rg.Count}, uv3={ba.Count})");
            }
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TexturesPrefix, StringComparison.Ordinal))
                return;

            var imp = (TextureImporter)assetImporter;
            string fn = Path.GetFileNameWithoutExtension(assetPath);
            string fnLow = fn.ToLowerInvariant();

            bool isNormal = fnLow.Contains("normal") || fnLow.Contains("bump");
            bool isLinearData = fnLow.Contains("roughness") || fnLow.Contains("mask");
            bool isDetail = assetPath.StartsWith(DetailPrefix, StringComparison.Ordinal);

            if (isNormal)
            {
                imp.textureType = TextureImporterType.NormalMap;
                imp.sRGBTexture = false;
            }
            else if (isLinearData)
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = false;
            }
            else
            {
                imp.textureType = TextureImporterType.Default;
                imp.sRGBTexture = true;
            }

            if (isDetail)
            {
                imp.wrapMode = TextureWrapMode.Repeat;
                imp.anisoLevel = 4;
            }

            imp.maxTextureSize = 2048;
            imp.textureCompression = TextureImporterCompression.CompressedHQ;
            imp.mipmapEnabled = true;
        }
    }
}
