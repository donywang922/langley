using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Langley.Unified.Editor
{
    // The FBX exporter splits Surface across two float2 channels.
    // Repack on every import, including when rebuilding the Unity Library.
    internal sealed class LangleyUnifiedImporter : AssetPostprocessor
    {
        private bool IsItem => assetPath.StartsWith("Assets/LangleyUnified/Items/", StringComparison.Ordinal)
            && assetPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        public override uint GetVersion() => 3;

        private void OnPreprocessModel()
        {
            // Existing models retain their checked-in importer settings.
            if (!IsItem || !assetImporter.importSettingsMissing) return;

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
            if (!IsItem || material == null)
                return null;
            string assetId = Path.GetFileNameWithoutExtension(assetPath);
            string san = System.Text.RegularExpressions.Regex.Replace(material.name, @"[^A-Za-z0-9_.-]+", "_").Trim('_', '.', '-');
            if (string.IsNullOrEmpty(san)) san = "mat";
            string dir = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            string localMatPath = $"{dir}/{assetId}_{san}.mat";
            return AssetDatabase.LoadAssetAtPath<Material>(localMatPath);
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (!IsItem)
                return;

            var processed = new HashSet<Mesh>();
            foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
            {
                PackSurfaceUV3(mf.sharedMesh, processed);
                if (assetPath.EndsWith("/34_Swatch_Wheel/Art/m19.fbx", StringComparison.Ordinal) && mf.sharedMesh)
                    SwatchImport.Encode(mf.sharedMesh);
                // The meter leads hang outside their stowed bounds in the vertex shader.
                if (assetPath.EndsWith("/m03.fbx", StringComparison.OrdinalIgnoreCase) &&
                    (mf.name == "RedLine" || mf.name == "BlackLine") && mf.sharedMesh)
                    mf.sharedMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 1.6f);
            }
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

            if (mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord3) == 4) return;
            if (rg.Count == vCount && ba.Count == vCount)
            {
                var surf4 = new List<Vector4>(vCount);
                for (int i = 0; i < vCount; i++)
                    surf4.Add(new Vector4(rg[i].x, rg[i].y, ba[i].x, ba[i].y));

                mesh.SetUVs(3, surf4);
                mesh.SetUVs(2, (List<Vector2>)null);
            }
            else
            {
                Debug.LogWarning($"[LangleyUnified] Unexpected UV2/UV3 counts on mesh '{mesh.name}' (v={vCount}, uv2={rg.Count}, uv3={ba.Count})");
            }
        }
    }
}
