using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using VRC.Core;
using VRC.SDK3.Components;
using VRC.Udon;

namespace Langley.Editor
{
    internal sealed class RoomImport : AssetPostprocessor
    {
        internal const string Root = "Assets/Langley";
        internal const string MeshDirectory = Root + "/Meshes/";
        private const string TextureDirectory = Root + "/Textures/";

        private static readonly HashSet<string> ProbeLit = new HashSet<string>
        {
            "DuvetButton", "WallOutlet", "SmokeDetector", "LightSwitch", "LampClips", "SwitchRocker",
        };

        public override uint GetVersion() => 11;

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MeshDirectory, StringComparison.Ordinal))
                return;

            var model = (ModelImporter)assetImporter;
            model.globalScale = 1;
            model.useFileScale = true;
            model.bakeAxisConversion = true;
            model.importCameras = false;
            model.importLights = false;
            model.importAnimation = false;
            model.importBlendShapes = false;
            model.generateSecondaryUV = !assetPath.EndsWith("/DeskDevices.fbx", StringComparison.Ordinal) &&
                !assetPath.EndsWith("/PhoneStand.fbx", StringComparison.Ordinal) &&
                !assetPath.EndsWith("/YoYo.fbx", StringComparison.Ordinal);
            model.secondaryUVMarginMethod = ModelImporterSecondaryUVMarginMethod.Calculate;
            var filename = Path.GetFileNameWithoutExtension(assetPath);
            model.secondaryUVMinLightmapResolution = filename == "ComputerDesk" || filename == "SewingDesk"
                ? 64
                : (filename == "Blinds" ? 48 : (filename == "DrawerCabinet" ? 24 : 20));
            model.secondaryUVMinObjectScale = 1;
            model.meshCompression = filename == "DeskDevices" || filename == "PhoneStand" || filename == "YoYo" ? ModelImporterMeshCompression.High : ModelImporterMeshCompression.Low;
            model.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
        }

        private Material OnAssignMaterialModel(Material material, Renderer renderer)
        {
            return assetPath.StartsWith(MeshDirectory, StringComparison.Ordinal)
                ? AssetDatabase.LoadAssetAtPath<Material>(RoomWorkflow.MaterialPath(material.name))
                : null;
        }

        private void OnPostprocessModel(GameObject model)
        {
            if (!assetPath.StartsWith(MeshDirectory, StringComparison.Ordinal))
                return;

            foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
            {
                // Of the desk and room props only the glass mat receives a lightmap.
                if (filter.name == "Sakura" && !filter.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                    Unwrapping.GenerateSecondaryUVSet(filter.sharedMesh);
                ConfigureStaticMesh(filter);
            }
        }

        internal static void ConfigureStaticMesh(MeshFilter filter)
        {
            var renderer = filter.GetComponent<MeshRenderer>();
            if (renderer == null)
                return;

            if (filter.name == "WindowGlass" || filter.name == "WindowBackdrop")
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                if (filter.name == "WindowBackdrop")
                {
                    renderer.receiveShadows = false;
                    renderer.lightProbeUsage = LightProbeUsage.Off;
                    renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                }
                return;
            }

            var probeLit = ProbeLit.Contains(filter.name);
            var flags = StaticEditorFlags.BatchingStatic;
            if (filter.name == "SwitchRocker")
                flags = 0;
            if (!probeLit)
                flags |= StaticEditorFlags.ContributeGI;
            if (RoomWorkflow.ProbeProp(filter.name))
            {
                probeLit = true;
                renderer.scaleInLightmap = 0;
            }
            if (RoomWorkflow.MovableDeskPart(filter.name)) flags = 0;
            GameObjectUtility.SetStaticEditorFlags(filter.gameObject, flags);
            if (filter.name == "P_ThreadBin") filter.gameObject.isStatic = true;
            renderer.receiveGI = probeLit ? ReceiveGI.LightProbes : ReceiveGI.Lightmaps;
            if (filter.name == "DrawerCabinet")
                renderer.scaleInLightmap = 2.2f;
            if (filter.name == "MonitorRiser")
                renderer.scaleInLightmap = 4.0f;
            if (filter.name == "ComputerDesk" || filter.name == "SewingDesk")
                renderer.scaleInLightmap = 5.5f;
            if (filter.name == "CarpetFloor")
                renderer.scaleInLightmap = 2.0f;
            if (filter.name == "BedFrame")
                renderer.scaleInLightmap = 2.0f;
            if (filter.name == "BedSheet")
                renderer.scaleInLightmap = 2.0f;
            if (filter.name == "WindowSill")
                renderer.scaleInLightmap = 2.5f;
            if (filter.name == "Blinds")
                renderer.scaleInLightmap = 1.5f;
        }

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(TextureDirectory, StringComparison.Ordinal))
                return;

            var texture = (TextureImporter)assetImporter;
            var textureName = Path.GetFileNameWithoutExtension(assetPath);
            texture.maxTextureSize = textureName switch
            {
                "P_BasketLower" or "P_BasketUpper" or "P_ManualEN" or "P_Melon" or "P_Square" or "P_MarkerBox" => 512,
                "LidInk" or "FleecePile" => 1024,
                "YoYo" or "Embroidery" or "ChairLever" => 512,
                "P_Marker" or "P_MarkerBlue" or "P_MarkerGold" or "P_MarkerCoral" => 512,
                "P_Brother" or "P_Meter" or "P_F15" or "P_DressForm" or "P_Quest" or "GameSir" or "DeskVisibility" => 512,
                "Sakura" or "Huntsman" or "HuntsmanLED" or "Strix" => 1024,
                "VG279Q3A" or "SA240Y" or "MiniLab" or "Intuos" or "SlimBlade" or "DeathAdder" or "G432" => 512,
                "JoineryAtlas" or "BedPine" or "WindowNight" => 1024,
                "EntryMat" or "Carpet" or "CarpetNormal" or "CarpetHeight" or "BedSheet" or "BedSheetCreaseNormal" => 512,
                _ => 256,
            };
            texture.textureCompression = TextureImporterCompression.CompressedHQ;
            if (textureName == "FleecePile")
            {
                // Independent linear slope and height channels, not a colour or a Unity normal map.
                texture.sRGBTexture = false;
                texture.textureCompression = TextureImporterCompression.Uncompressed;
            }
            texture.alphaSource = TextureImporterAlphaSource.None;
            bool screen = textureName.StartsWith("Display", StringComparison.Ordinal);
            if (screen)
            {
                // Panel UV restores the 16:9 aspect of the power-of-two BC1 texture.
                texture.maxTextureSize = textureName == "DisplayDesktop" ? 1024 : 512;
                texture.npotScale = TextureImporterNPOTScale.ToNearest;
                texture.wrapMode = TextureWrapMode.Clamp;
            }
            // Opaque RGB textures do not need an alpha channel.
            if (screen || textureName is "JoineryAtlas" or "BedPine" or "YoYo" or "Strix")
            {
                var settings = texture.GetPlatformTextureSettings("Standalone");
                settings.overridden = true;
                settings.maxTextureSize = texture.maxTextureSize;
                settings.format = TextureImporterFormat.DXT1;
                settings.compressionQuality = 100;
                texture.SetPlatformTextureSettings(settings);
            }
            texture.mipmapEnabled = true;
            texture.anisoLevel = 8;
            if (screen) return;
            if (textureName.EndsWith("Normal", StringComparison.Ordinal))
                texture.textureType = TextureImporterType.NormalMap;
            if (textureName.EndsWith("Height", StringComparison.Ordinal))
                texture.sRGBTexture = false;
            texture.wrapMode = textureName == "JoineryAtlas" || textureName == "EntryMat" || textureName == "BedPine" || textureName == "WindowNight"
                ? TextureWrapMode.Clamp
                : TextureWrapMode.Repeat;
        }
    }

    internal static partial class RoomWorkflow
    {
        private const string Root = RoomImport.Root;
        private const string ScenePath = Root + "/LangleyRoom.unity";
        private const string SettingsPath = Root + "/RoomLighting.lighting";
        private const string MaterialFolder = Root + "/Materials";
        private const int WorldBudget = 20_000_000;
        private static readonly string[] Models = { "Room", "Blinds", "ComputerDesk", "SewingDesk", "DrawerCabinet", "Bed" };
        private static readonly HashSet<string> SolidMeshes = new HashSet<string>
        {
            "CarpetFloor", "Ceiling", "WallDesk", "WallBed", "WallWindow", "WallEntry", "WindowSill",
            "WindowFrame", "WindowGlass", "EntryDoor", "ClosetDoors", "ComputerDesk", "MonitorRiser",
            "SewingDesk", "DrawerCabinet", "BedFrame", "Mattress",
        };

        internal static string MaterialPath(string name) => $"{MaterialFolder}/{name}.mat";

        [MenuItem("Langley/Open or Create Room", priority = 10)]
        private static void OpenFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                OpenOrCreateRoom();
        }

        [MenuItem("Langley/Bake Room Lighting", priority = 11)]
        private static void BakeFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Bake(OpenOrCreateRoom());
        }

        [MenuItem("Langley/Measure Windows Scene Bundle", priority = 12)]
        private static void MeasureFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                Measure(OpenOrCreateRoom());
        }

        [MenuItem("Langley/Capture Baked Room Preview", priority = 13)]
        private static void CaptureFromMenu()
        {
            if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                CaptureRoom(OpenOrCreateRoom());
        }

        public static void BakeAndMeasure()
        {
            var scene = OpenOrCreateRoom();
            Bake(scene);
            CaptureRoom(scene);
            Measure(scene);
        }

        private static Scene OpenOrCreateRoom()
        {
            EnsureBedMaterials();
            EnsureWindowMaterial();
            if (SceneManager.GetActiveScene().path == ScenePath)
                return SceneManager.GetActiveScene();
            if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null)
                return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            CreateMaterials();
            foreach (var model in Models)
                AssetDatabase.ImportAsset(RoomImport.MeshDirectory + model + ".fbx", ImportAssetOptions.ForceUpdate);

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var geometry = new GameObject("Room Geometry");
            foreach (var name in Models)
            {
                var model = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory + name + ".fbx");
                if (model == null)
                    throw new InvalidOperationException($"Missing imported Langley model {name}");

                var instance = (GameObject)PrefabUtility.InstantiatePrefab(model, geometry.transform);
                foreach (var mesh in instance.GetComponentsInChildren<MeshFilter>())
                {
                    RoomImport.ConfigureStaticMesh(mesh);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mesh.gameObject);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(mesh.GetComponent<MeshRenderer>());
                }
            }

            EnsureColliders(geometry);

            var settings = new LightingSettings
            {
                lightmapper = LightingSettings.Lightmapper.ProgressiveCPU,
                bakedGI = true,
                realtimeGI = false,
                autoGenerate = false,
                lightmapResolution = 38f,
                lightmapMaxSize = 512,
                lightmapPadding = 3,
                directionalityMode = LightmapsMode.CombinedDirectional,
                lightmapCompression = LightmapCompression.HighQuality,
                directSampleCount = 128,
                indirectSampleCount = 256,
                environmentSampleCount = 128,
                maxBounces = 4,
                ao = true,
                aoMaxDistance = .12f,
                aoExponentIndirect = 1.0f,
                aoExponentDirect = .25f,
                filteringMode = LightingSettings.FilterMode.Advanced,
                denoiserTypeDirect = LightingSettings.DenoiserType.None,
                filterTypeDirect = LightingSettings.FilterType.None,
                filteringGaussianRadiusDirect = 0,
            };
            var previous = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
            if (previous != null)
            {
                UnityEngine.Object.DestroyImmediate(settings);
                settings = previous;
            }
            else
            {
                AssetDatabase.CreateAsset(settings, SettingsPath);
            }
            Lightmapping.lightingSettings = settings;
            SetupLighting(geometry.transform);
            SetupWorld(geometry.transform);
            ValidateSource(scene);
            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException("Could not save the Langley room scene");
            AssetDatabase.SaveAssets();
            return scene;
        }

        private static void CreateMaterials()
        {
            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(Root, "Materials");

            MakeMaterial("JoineryAtlas", .21f, "JoineryAtlas");
            MakeMaterial("Carpet", .08f, "Carpet");
            MakeMaterial("Wall", .12f, "Wall");
            MakeMaterial("Ceiling", .09f, "Ceiling");
            MakeMaterial("EntryMat", .08f, "EntryMat");
            var diffuser = MakeMaterial("LampDiffuser", .43f);
            diffuser.color = new Color(.96f, .97f, .98f);
            diffuser.EnableKeyword("_EMISSION");
            diffuser.SetColor("_EmissionColor", new Color(.97f, .985f, 1f) * 1.15f);
            diffuser.globalIlluminationFlags = MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            EditorUtility.SetDirty(diffuser);

            var glass = MakeMaterial("WindowGlass", .72f);
            glass.color = new Color(.67f, .72f, .76f, .15f);
            glass.SetOverrideTag("RenderType", "Transparent");
            glass.SetFloat("_Mode", 3);
            glass.SetInt("_SrcBlend", (int)BlendMode.One);
            glass.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            glass.SetInt("_ZWrite", 0);
            glass.EnableKeyword("_ALPHAPREMULTIPLY_ON");
            glass.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(glass);
            AssetDatabase.SaveAssets();
        }

        private static void EnsureBedMaterials()
        {
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("BedPine")) != null &&
                AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("BedSheet")) != null)
                return;

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(Root, "Materials");
            MakeMaterial("BedPine", .21f, "BedPine");
            MakeMaterial("BedSheet", .06f, "BedSheet");
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(RoomImport.MeshDirectory + "Bed.fbx", ImportAssetOptions.ForceUpdate);
        }

        private static void EnsureWindowMaterial()
        {
            const string name = "WindowNight";
            if (AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(name)) != null)
                return;

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
                AssetDatabase.CreateFolder(Root, "Materials");
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{name}.png");
            if (texture == null)
                throw new InvalidOperationException("Missing WindowNight.png in the Langley textures");
            var material = new Material(Shader.Find("Unlit/Texture")) { name = name, mainTexture = texture };
            AssetDatabase.CreateAsset(material, MaterialPath(name));
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(RoomImport.MeshDirectory + "Room.fbx", ImportAssetOptions.ForceUpdate);
        }

        private static Material MakeMaterial(string name, float smoothness, string texture = null)
        {
            var existing = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(name));
            if (existing != null)
                return existing;

            var material = new Material(Shader.Find("Standard")) { name = name };
            material.SetFloat("_Glossiness", smoothness);
            if (texture != null)
                material.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{texture}.png");
            AssetDatabase.CreateAsset(material, MaterialPath(name));
            return material;
        }

        private static void EnsureSurfaceNormals(Vector3? ceilingLightPos = null)
        {
            foreach (var (name, strength) in new[] { ("Carpet", .85f), ("Wall", .35f), ("BedSheet", .22f) })
            {
                var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(name));
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/{name}Normal.png");
                if (normal == null)
                    throw new InvalidOperationException($"Missing normal map for {name}");
                if (name == "Carpet")
                {
                    var pomShader = Shader.Find("Langley/CarpetPOM");
                    if (pomShader == null)
                        throw new InvalidOperationException("Missing Langley/CarpetPOM shader");
                    if (material.shader != pomShader)
                        material.shader = pomShader;
                    var height = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/CarpetHeight.png");
                    if (height == null)
                        throw new InvalidOperationException("Missing CarpetHeight.png for Carpet POM");
                    material.SetTexture("_HeightMap", height);
                    material.SetFloat("_HeightScale", .028f);
                    material.SetFloat("_GrazingBias", .22f);
                    material.SetFloat("_MinSteps", 10f);
                    material.SetFloat("_MaxSteps", 28f);
                    material.SetFloat("_CavityAO", .26f);
                    material.SetFloat("_MicroShadow", .34f);
                    material.SetFloat("_SheenStrength", .14f);
                    material.SetFloat("_Glossiness", .06f);
                    material.SetFloat("_FadeStart", 2.0f);
                    material.SetFloat("_FadeEnd", 4.2f);
                    if (ceilingLightPos.HasValue)
                        material.SetVector("_CeilingLightPos", new Vector4(ceilingLightPos.Value.x, ceilingLightPos.Value.y, ceilingLightPos.Value.z, 1f));
                }
                material.SetTexture("_BumpMap", normal);
                material.SetFloat("_BumpScale", strength);
                material.EnableKeyword("_NORMALMAP");
                if (name == "BedSheet")
                {
                    material.SetFloat("_Glossiness", .04f);
                    var crease = AssetDatabase.LoadAssetAtPath<Texture2D>($"{Root}/Textures/BedSheetCreaseNormal.png");
                    if (crease != null)
                    {
                        material.SetTexture("_DetailNormalMap", crease);
                        material.SetFloat("_DetailNormalMapScale", .62f);
                        material.SetTextureScale("_DetailAlbedoMap", new Vector2(.125f, .125f));
                        material.EnableKeyword("_DETAIL_MULX2");
                    }
                }
                EditorUtility.SetDirty(material);
            }
            AssetDatabase.SaveAssets();
        }

        private static MeshRenderer FindMesh(Transform geometry, string name) => geometry
            .GetComponentsInChildren<MeshRenderer>().Single(renderer => renderer.name == name);

        private static void EnsureColliders(GameObject geometry)
        {
            foreach (var filter in geometry.GetComponentsInChildren<MeshFilter>())
                if (SolidMeshes.Contains(filter.name) && !filter.TryGetComponent<MeshCollider>(out _))
                    filter.gameObject.AddComponent<MeshCollider>().sharedMesh = filter.sharedMesh;
        }

        private static void SyncModelPositions(Transform geometry)
        {
            foreach (Transform instance in geometry)
            {
                if (!instance.TryGetComponent<MeshFilter>(out _))
                    continue;

                var source = PrefabUtility.GetCorrespondingObjectFromSource(instance);
                if (source == null || !AssetDatabase.GetAssetPath(source).StartsWith(RoomImport.MeshDirectory, StringComparison.Ordinal)
                    || instance.localPosition == source.localPosition)
                    continue;

                // A single-mesh FBX can expose the object pivot as its root. The
                // instance's default position override survives later FBX imports.
                instance.localPosition = source.localPosition;
                PrefabUtility.RecordPrefabInstancePropertyModifications(instance);
            }
        }

        private static void SetupLighting(Transform geometry)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.14f, .145f, .155f);
            RenderSettings.reflectionIntensity = .38f;
            var lights = new GameObject("Baked Lighting").transform;
            var fixture = FindMesh(geometry, "CeilingLamp").bounds;
            var ceiling = FindMesh(geometry, "Ceiling").bounds.min.y;
            var window = FindMesh(geometry, "WindowGlass").bounds;
            var center = FindMesh(geometry, "CarpetFloor").bounds.center;
            var inward = Vector3.ProjectOnPlane(center - window.center, Vector3.up).normalized;

            AddPoint(lights, "Ceiling diffuser", new Vector3(fixture.center.x, fixture.min.y - .025f, fixture.center.z),
                new Color(.992f, .992f, 1f), 1.42f, 8f, .085f);
            AddArea(lights, "Ceiling bounce", new Vector3(fixture.center.x, ceiling - .10f, fixture.center.z),
                Vector3.up, new Vector2(.24f, .24f), new Color(.995f, .993f, 1f), 8.5f, 3f);
            AddArea(lights, "Window dusk spill", window.center - inward * .09f + Vector3.up * .04f,
                inward + Vector3.down * .11f, new Vector2(1.62f, 1.10f), new Color(.84f, .89f, .98f), .14f, 7f);

            var probes = new GameObject("Player Light Probes").AddComponent<LightProbeGroup>();
            probes.transform.SetParent(lights, false);
            var floor = FindMesh(geometry, "CarpetFloor").bounds;
            var positions = new List<Vector3>();
            foreach (var elevation in new[] { .90f, 1.48f, 2.13f })
            foreach (var fx in new[] { .16f, .50f, .84f })
            foreach (var fz in new[] { .13f, .48f, .84f })
                positions.Add(new Vector3(Mathf.Lerp(floor.min.x, floor.max.x, fx), elevation,
                    Mathf.Lerp(floor.min.z, floor.max.z, fz)));
            probes.probePositions = positions.ToArray();
        }

        private static void EnsureWindowReflection(Scene scene)
        {
            var lighting = scene.GetRootGameObjects().Single(obj => obj.name == "Baked Lighting");
            if (lighting.transform.Find("Room Reflection"))
                return;

            var probe = new GameObject("Room Reflection").AddComponent<ReflectionProbe>();
            probe.transform.SetParent(lighting.transform, false);
            probe.transform.localPosition = new Vector3(1.25f, 1.35f, 1.83f);
            probe.center = new Vector3(.31f, -.11f, -.01f);
            probe.size = new Vector3(3.55f, 2.56f, 3.74f);
            probe.mode = ReflectionProbeMode.Baked;
            probe.boxProjection = true;
            probe.resolution = 64;
            probe.intensity = .60f;
            probe.hdr = false;
            probe.farClipPlane = 32f;
        }

        private static void AddPoint(Transform parent, string name, Vector3 position,
            Color color, float intensity, float range, float shadowRadius)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.position = position;
            light.type = LightType.Point;
            light.lightmapBakeType = LightmapBakeType.Baked;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadowRadius = shadowRadius;
            light.shadows = LightShadows.Soft;
        }

        private static void AddArea(Transform parent, string name, Vector3 position, Vector3 direction,
            Vector2 size, Color color, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            var up = Mathf.Abs(direction.normalized.y) > .95f ? Vector3.forward : Vector3.up;
            light.transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, up));
            light.type = LightType.Rectangle;
            light.lightmapBakeType = LightmapBakeType.Baked;
            light.areaSize = size;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.Soft;
        }

        private static void SetupWorld(Transform geometry)
        {
            var world = new GameObject("VRChat World");
            var descriptor = world.AddComponent<VRCSceneDescriptor>();
            if (world.GetComponent<PipelineManager>() == null)
                world.AddComponent<PipelineManager>();

            // The descriptor alone leaves jump impulse at zero. Keep the SDK's movement defaults.
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Packages/com.vrchat.worlds/Samples/UdonExampleScene/Prefabs/VRCWorld.prefab");
            var settings = prefab.GetComponents<UdonBehaviour>()
                .Single(u => u.programSource && u.programSource.name == "VRCWorldSettings");
            var movement = world.AddComponent<UdonBehaviour>();
            movement.programSource = settings.programSource;
            movement.SyncMethod = settings.SyncMethod;
            movement.AssignProgramAndVariables(settings.programSource.SerializedProgramAsset, settings.publicVariables);

            var floor = FindMesh(geometry, "CarpetFloor").bounds;
            var door = FindMesh(geometry, "EntryDoor").bounds;
            var inward = new Vector3(0, 0, Mathf.Sign(floor.center.z - door.center.z));
            var spawn = new GameObject("Spawn").transform;
            spawn.SetParent(world.transform, false);
            spawn.SetPositionAndRotation(new Vector3(door.center.x, floor.max.y + .025f, door.center.z) + inward * .58f,
                Quaternion.LookRotation(inward));
            descriptor.spawns = new[] { spawn };
        }

        private static MeshRenderer[] ValidateSource(Scene scene)
        {
            var geometry = scene.GetRootGameObjects().Single(root => root.name == "Room Geometry");
            var renderers = geometry.GetComponentsInChildren<MeshRenderer>()
                .Concat(MarkerRenderers(scene)).ToArray();
            long triangles = 0;
            foreach (var renderer in renderers)
            {
                var mesh = renderer.GetComponent<MeshFilter>().sharedMesh;
                if (mesh.subMeshCount != 1 || renderer.sharedMaterials.Length != 1 ||
                    !AssetDatabase.GetAssetPath(renderer.sharedMaterial).StartsWith(MaterialFolder, StringComparison.Ordinal))
                    throw new InvalidOperationException($"Invalid mesh/material assignment on {renderer.name}");
                if (renderer.receiveGI == ReceiveGI.Lightmaps && !mesh.HasVertexAttribute(VertexAttribute.TexCoord1))
                    throw new InvalidOperationException($"Missing lightmap UVs on {renderer.name}");
                triangles += mesh.GetIndexCount(0) / 3;
            }

            var floor = FindMesh(geometry.transform, "CarpetFloor").bounds;
            var top = FindMesh(geometry.transform, "Ceiling").bounds;
            if (Mathf.Abs(floor.size.x - 3.14f) > .01f || Mathf.Abs(floor.size.z - 3.64f) > .01f ||
                Mathf.Abs(top.min.y - floor.max.y - 2.48f) > .01f)
                throw new InvalidOperationException($"Incorrect FBX scale or up axis. Floor {floor}, ceiling {top}");
            Debug.Log($"Langley: {renderers.Length} meshes, {triangles} triangles, " +
                $"{renderers.Select(renderer => renderer.sharedMaterial).Distinct().Count()} shared materials.");
            return renderers;
        }

        static void PrepareDoors(Transform geometry)
        {
            // Mirror build_room.py's 4x4 atlas. A point sample per tile keeps
            // the chrome off the painted wood even at steep viewing angles.
            var mat = MakeMaterial("DoorFinish", .35f, "JoineryAtlas");
            var path = $"{Root}/Textures/DoorFinish.asset";
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (!mask)
            {
                mask = new Texture2D(4, 4, TextureFormat.RGBA32, false, true);
                AssetDatabase.CreateAsset(mask, path);
            }
            mask.filterMode = FilterMode.Point;
            mask.wrapMode = TextureWrapMode.Clamp;
            for (int tile = 0; tile < 16; tile++)
                mask.SetPixel(tile % 4, 3 - tile / 4, tile == 4 || tile == 7
                    ? new Color(.79f, 0, 0, .92f) : new Color(0, 0, 0, .35f));
            mask.Apply();
            EditorUtility.SetDirty(mask);
            mat.SetTexture("_MetallicGlossMap", mask);
            mat.SetFloat("_GlossMapScale", 1);
            mat.EnableKeyword("_METALLICGLOSSMAP");
            EditorUtility.SetDirty(mat);
            foreach (var name in new[] { "EntryDoor", "ClosetDoors" })
            {
                var renderer = FindMesh(geometry, name);
                renderer.sharedMaterial = mat;
                PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            }
        }

        private static void Bake(Scene scene)
        {
            if (GameObject.Find("Room Assembly")) { BakeAssembly(scene); return; }
            var geometry = scene.GetRootGameObjects().Single(root => root.name == "Room Geometry");
            EnsureDesk(geometry.transform);
            SetupPhone(geometry.transform);
            EnsureMarkers(scene, geometry.transform);
            SyncModelPositions(geometry.transform);
            PrepareDoors(geometry.transform);
            var duvet = GameObject.Find(DuvetRoot);
            if (duvet) FitDuvetButton(duvet, geometry.transform);
            var lightmapScales = new Dictionary<string, float>
            {
                { "DrawerCabinet", 2.2f },
                { "MonitorRiser", 4.0f },
                { "ComputerDesk", 5.5f },
                { "SewingDesk", 5.5f },
                { "CarpetFloor", 2.0f },
                { "BedFrame", 2.0f },
                { "BedSheet", 2.0f },
                { "WindowSill", 2.5f },
                { "Blinds", 1.5f },
            };
            foreach (var filter in geometry.GetComponentsInChildren<MeshFilter>())
            {
                if (lightmapScales.TryGetValue(filter.name, out var targetScale))
                {
                    var renderer = filter.GetComponent<MeshRenderer>();
                    if (renderer != null && Mathf.Abs(renderer.scaleInLightmap - targetScale) > .01f)
                    {
                        renderer.scaleInLightmap = targetScale;
                        PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
                    }
                }
            }
            EnsureWindowReflection(scene);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.14f, .145f, .155f);
            var diffuserMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath("LampDiffuser"));
            if (diffuserMat != null)
            {
                diffuserMat.color = new Color(.96f, .97f, .98f);
                diffuserMat.SetColor("_EmissionColor", new Color(.98f, .985f, 1f) * 1.15f);
                EditorUtility.SetDirty(diffuserMat);
            }
            var lightingRoot = scene.GetRootGameObjects().Single(obj => obj.name == "Baked Lighting").transform;
            DeskProbes(lightingRoot);
            PrepareMovingSurfaces(geometry.transform);
            var fixtureBounds = FindMesh(geometry.transform, "CeilingLamp").bounds;
            var ceilingDiffuser = lightingRoot.Find("Ceiling diffuser")?.GetComponent<Light>();
            if (ceilingDiffuser != null)
            {
                ceilingDiffuser.type = LightType.Point;
                ceilingDiffuser.transform.position = new Vector3(fixtureBounds.center.x, fixtureBounds.min.y - .025f, fixtureBounds.center.z);
                ceilingDiffuser.color = new Color(.992f, .992f, 1f);
                ceilingDiffuser.intensity = 1.42f;
                ceilingDiffuser.range = 8f;
                ceilingDiffuser.shadowRadius = .085f;
                ceilingDiffuser.shadows = LightShadows.Soft;
                EditorUtility.SetDirty(ceilingDiffuser);
            }
            var ceilingBounce = lightingRoot.Find("Ceiling bounce")?.GetComponent<Light>();
            if (ceilingBounce != null)
            {
                ceilingBounce.areaSize = new Vector2(.24f, .24f);
                ceilingBounce.color = new Color(.995f, .993f, 1f);
                ceilingBounce.intensity = 8.5f;
                ceilingBounce.range = 3f;
                EditorUtility.SetDirty(ceilingBounce);
            }
            var windowSpill = lightingRoot.Find("Window dusk spill")?.GetComponent<Light>();
            if (windowSpill != null)
            {
                windowSpill.color = new Color(.84f, .89f, .98f);
                windowSpill.intensity = .14f;
                EditorUtility.SetDirty(windowSpill);
            }
            EnsureSurfaceNormals(ceilingDiffuser != null ? ceilingDiffuser.transform.position : (Vector3?)null);
            var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(SettingsPath);
            if (settings != null)
            {
                settings.directionalityMode = LightmapsMode.CombinedDirectional;
                settings.directSampleCount = 128;
                settings.aoMaxDistance = .12f;
                settings.aoExponentIndirect = 1.0f;
                settings.aoExponentDirect = .25f;
                settings.filteringMode = LightingSettings.FilterMode.Advanced;
                settings.denoiserTypeDirect = LightingSettings.DenoiserType.None;
                settings.filterTypeDirect = LightingSettings.FilterType.None;
                settings.filteringGaussianRadiusDirect = 0;
                settings.filteringGaussianRadiusAO = 1;
                EditorUtility.SetDirty(settings);
            }
            var renderers = ValidateSource(scene);
            EnsureColliders(geometry);
            var night = BakeNight(lightingRoot, renderers, diffuserMat);
            if (Lightmapping.isRunning || !Lightmapping.Bake())
                throw new InvalidOperationException("Unity did not complete the room light bake");

            var maps = LightmapSettings.lightmaps;
            var valid = renderers.Count(renderer => renderer.lightmapIndex >= 0 && renderer.lightmapIndex < maps.Length);
            var expected = renderers.Count(renderer => renderer.receiveGI == ReceiveGI.Lightmaps &&
                GameObjectUtility.AreStaticEditorFlagsSet(renderer.gameObject, StaticEditorFlags.ContributeGI));
            if (maps.Length == 0 || valid != expected)
                throw new InvalidOperationException($"Incomplete light bake: {valid}/{expected} eligible meshes.");
            ProbeReadings("Day");
            BindSwitch(geometry.transform, lightingRoot, night);
            BuildWorkstation(geometry.transform);
            SetupYoYo(geometry.transform);
            SetupChair(geometry.transform);
            SetupPrism(geometry.transform);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Debug.Log($"Langley bake: {maps.Length} lightmaps ({string.Join(", ", maps.Select(map => $"{map.lightmapColor.width}×{map.lightmapColor.height}"))}), {valid} baked renderers.");
        }

        private static string OutputPath(string name) => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", ".work", name));

        private static void Measure(Scene scene)
        {
            const string name = "langley-room";
            var directory = OutputPath("bundle");
            Directory.CreateDirectory(directory);
            var definition = new AssetBundleBuild { assetBundleName = name, assetNames = new[] { scene.path } };
            var result = BuildPipeline.BuildAssetBundles(directory, new[] { definition },
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                BuildTarget.StandaloneWindows64);
            if (result == null)
                throw new InvalidOperationException("The Windows scene bundle failed to build");
            var bytes = new FileInfo(Path.Combine(directory, name)).Length;
            Debug.Log($"Langley Windows scene bundle: {bytes:N0} bytes / {WorldBudget:N0} budget.");
            if (bytes > WorldBudget)
                throw new InvalidOperationException("The Langley scene bundle exceeds the 20 MB budget");
        }

        private static void CaptureView(Camera view, Vector3 position, Vector3 target, float fov, string filename)
        {
            var image = new Texture2D(1600, 1250, TextureFormat.RGB24, false);
            var targetTex = RenderTexture.GetTemporary(image.width, image.height, 24, RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                view.transform.position = position;
                view.transform.LookAt(target);
                view.fieldOfView = fov;
                view.nearClipPlane = .035f;
                view.targetTexture = targetTex;
                view.Render();
                RenderTexture.active = targetTex;
                image.ReadPixels(new Rect(0, 0, image.width, image.height), 0, 0);
                image.Apply();
                var path = OutputPath(filename);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(path, image.EncodeToJPG(92));
            }
            finally
            {
                RenderTexture.active = previous;
                view.targetTexture = null;
                RenderTexture.ReleaseTemporary(targetTex);
                UnityEngine.Object.DestroyImmediate(image);
            }
        }

        private static void CaptureRoom(Scene scene)
        {
            var geometry = scene.GetRootGameObjects().Single(root => root.name == "Room Geometry").transform;
            var spawn = scene.GetRootGameObjects().Single(root => root.name == "VRChat World").transform.Find("Spawn");
            var desk = FindMesh(geometry, "ComputerDesk").bounds.center;
            var window = FindMesh(geometry, "WindowGlass").bounds.center;
            var bed = FindMesh(geometry, "BedFrame").bounds;
            var sheet = FindMesh(geometry, "BedSheet").bounds;
            var midpoint = (desk + window) / 2;
            var view = new GameObject("Temporary room camera").AddComponent<Camera>();
            try
            {
                CaptureView(view, spawn.position + Vector3.up * 1.58f, new Vector3(midpoint.x, .99f, midpoint.z), 68f, "room-lighting.jpg");
                CompareDeskLighting(view, geometry);

                // Bed overview matching IMG_8378 (from near foot-desk side looking toward headboard & desk corner)
                var toDesk = Vector3.ProjectOnPlane(desk - bed.center, Vector3.up).normalized;
                var toFoot = Vector3.ProjectOnPlane(spawn.position - bed.center, Vector3.up);
                toFoot = (toFoot - Vector3.Dot(toFoot, toDesk) * toDesk).normalized;
                var bedCenter = new Vector3(sheet.center.x, .42f, sheet.center.z);
                CaptureView(view, bedCenter + toFoot * 1.95f + toDesk * .78f + Vector3.up * 1.02f,
                    bedCenter - toFoot * .12f + toDesk * .08f, 54f, "bed-detail.jpg");

                // Close-up of front-right hanging corner matching crop_corner.jpg
                var corner = bedCenter + toFoot * .96f + toDesk * .72f;
                CaptureView(view, corner + toFoot * .95f + toDesk * .48f + Vector3.up * .46f,
                    corner - toFoot * .18f - toDesk * .18f - Vector3.up * .06f, 44f, "bed-corner.jpg");

                // Close-up of MonitorRiser feet shadows on ComputerDesk (matching IMG_8381 low desk-level view)
                var riser = FindMesh(geometry, "MonitorRiser").bounds;
                var riserFront = new Vector3(riser.center.x, riser.min.y + .04f, riser.center.z);
                CaptureView(view, riserFront + toFoot * .58f - toDesk * .26f + Vector3.up * .11f,
                    riserFront - toDesk * .44f - toFoot * .04f, 45f, "riser-detail.jpg");

                // Close-up of front-right bed leg pressing into plush carpet (matching IMG_8382)
                var legCorner = new Vector3(bed.center.x, .05f, bed.center.z) + toFoot * 1.01f + toDesk * .765f;
                CaptureView(view, legCorner + toFoot * .36f + toDesk * .26f + Vector3.up * .18f,
                    legCorner + Vector3.up * .02f, 40f, "leg-carpet-detail.jpg");

                // Close-up of front-right computer desk cylindrical leg pressing into plush carpet (matching IMG_8383)
                var deskBounds = FindMesh(geometry, "ComputerDesk").bounds;
                var deskLeg = new Vector3(deskBounds.center.x, .05f, deskBounds.center.z) - toDesk * .629f + toFoot * .230f;
                CaptureView(view, deskLeg + toFoot * .38f + toDesk * .20f + Vector3.up * .20f,
                    deskLeg + Vector3.up * .02f, 40f, "desk-leg-carpet.jpg");

                // Close-up of LAGKAPTEN front edge hairline seam & worn chips (matching user close-up photo)
                var deskFrontMid = new Vector3(deskBounds.center.x, deskBounds.max.y, deskBounds.center.z) + toFoot * .305f;
                CaptureView(view, deskFrontMid + toFoot * .24f - toDesk * .05f + Vector3.up * .11f,
                    deskFrontMid - toFoot * .04f - toDesk * .02f - Vector3.up * .01f, 38f, "desk-edge-detail.jpg");

                // Close-up of WindowSill & blinds corner (verifying removal of black lightmap bleed stripe)
                var sill = FindMesh(geometry, "WindowSill").bounds;
                var sillNear = new Vector3(sill.max.x, sill.max.y, sill.min.z + .28f);
                CaptureView(view, sillNear + Vector3.right * .52f + Vector3.forward * .34f + Vector3.up * .22f,
                    sillNear + Vector3.forward * .05f - Vector3.up * .02f, 44f, "window-sill-detail.jpg");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(view.gameObject);
            }
        }
    }
}
