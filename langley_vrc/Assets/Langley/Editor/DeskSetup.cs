using UnityEditor;
using UnityEngine;
using UdonSharp;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        private static void EnsureDesk(Transform geometry)
        {
            if (!geometry.Find("DeskDevices"))
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory + "DeskDevices.fbx");
                PrefabUtility.InstantiatePrefab(prefab, geometry);
            }
            foreach (var name in Props)
                if (FindMesh(geometry, name).sharedMaterial?.name != name)
                    throw new System.InvalidOperationException("Unexpected desk material on " + name);

            var key = FindMesh(geometry, "SwitchRocker").transform;
            key.localRotation = Quaternion.Euler(8,0,0);
            PrefabUtility.RecordPrefabInstancePropertyModifications(key);
            var program = AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(Root + "/RoomLightSwitch.asset");
            if (!program || program.CompiledVersion != UdonSharpProgramVersion.CurrentVersion)
                UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
        }

        internal static bool ProbeProp(string name) =>
            name.StartsWith("P_") || (System.Array.IndexOf(Props, name) >= 0 && name != "Sakura");

        static readonly string[] Props = {
            "VG279Q3A", "VG279Q3AScreen", "SA240Y", "SA240YScreen", "Strix", "Huntsman",
            "Sakura", "DeathAdder", "Intuos", "SlimBlade", "MiniLab", "G432", "GameSir"
        };

        public static void FurnishRoom()
        {
            PrepareDesk();
            BakeAndMeasure();
        }

        public static void PrepareDesk()
        {
            var path = Root + "/RoomLightSwitch.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/RoomLightSwitch.cs");
                asset.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset, path);
                AssetDatabase.SaveAssets();
                UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            }
            foreach (var file in System.IO.Directory.GetFiles(Root + "/Textures", "P_*.png"))
            {
                var name = System.IO.Path.GetFileNameWithoutExtension(file);
                var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{name}.png");
                var mat = MakeMaterial(name, .21f, name);
                if (!texture) throw new System.InvalidOperationException("Missing prop texture " + name);
                mat.mainTexture = texture;
                if (name == "P_Graphite") mat.color = new Color(.1f,.1f,.11f);
                if (name == "P_Glass") mat.color = new Color(.16f,.17f,.2f);
                if (name == "P_Ivory") mat.color = new Color(.9f,.89f,.86f);
                EditorUtility.SetDirty(mat);
            }
            foreach (string name in Props)
            {
                float gloss = name.EndsWith("Screen") ? .56f : name == "Sakura" ? .37f : .23f;
                var mat = MakeMaterial(name, gloss, name);
                if (!mat.mainTexture)
                    throw new System.InvalidOperationException("Missing texture for " + name);
                if (name == "GameSir" || name == "Huntsman")
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{name}LED.png"));
                    mat.SetColor("_EmissionColor", Color.white * (name == "GameSir" ? 3f : 1.7f));
                    mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
                    EditorUtility.SetDirty(mat);
                }
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(RoomImport.MeshDirectory + "DeskDevices.fbx", ImportAssetOptions.ForceUpdate);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory + "DeskDevices.fbx");
            foreach (var r in prefab.GetComponentsInChildren<MeshRenderer>())
                Debug.Log($"Desk prop {r.name}: {r.sharedMaterial} {r.bounds}");
        }
    }
}
