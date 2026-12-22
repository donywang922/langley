using System;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string MirrorRoot = "Bed wall mirror";

        static MeshRenderer PaintedQuad(Transform parent, string name, string material, string shader)
        {
            var obj = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(obj.GetComponent<Collider>());
            obj.name = name;
            obj.transform.SetParent(parent, false);
            var surface = obj.GetComponent<MeshRenderer>();
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.receiveShadows = false;
            surface.lightProbeUsage = LightProbeUsage.Off;
            surface.reflectionProbeUsage = ReflectionProbeUsage.Off;
            surface.sharedMaterial = DeskMaterial(material,shader);
            if (!surface.sharedMaterial.shader.isSupported || ShaderUtil.ShaderHasError(surface.sharedMaterial.shader))
                throw new Exception("Check shader " + shader);
            return surface;
        }

        [MenuItem("Langley/Set up bed wall mirror and duvet ink")]
        public static void BuildMirror()
        {
            var scene = OpenOrCreateRoom();
            const string path = Root + "/WallMirror.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var program = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                program.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root + "/WallMirror.cs");
                program.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(program, path);
                AssetDatabase.SaveAssets();
            }
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            var geometry = GameObject.Find("Room Geometry").transform;
            var wall = FindMesh(geometry, "WallBed").bounds;
            var mattress = FindMesh(geometry, "Mattress").bounds;
            var old = GameObject.Find(MirrorRoot);
            if (old) Object.DestroyImmediate(old);
            var root = new GameObject(MirrorRoot);
            root.transform.position = new Vector3(wall.min.x, wall.center.y, wall.center.z);
            root.transform.rotation = Quaternion.Euler(0,90,0);
            var duvet = GameObject.Find(DuvetRoot);
            FitDuvetButton(duvet, geometry);
            var ink = duvet.transform.Find("Duvet ink");
            var button = PaintedQuad(root.transform,"Mirror button","MirrorInk","Langley/MirrorInk");
            button.transform.position = new Vector3(wall.min.x-.004f, ink.position.y, ink.position.z+.26f);
            button.transform.localScale = ink.localScale;
            var box = button.gameObject.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = Vector3.back*.0053f;
            box.size = new Vector3(1,1,.012f);
            var mirror = button.gameObject.AddUdonSharpComponent<WallMirror>();
            mirror.wall = root.transform;
            mirror.room = GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>();
            mirror.button = button;
            mirror.offIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/MirrorOff.png");
            mirror.onIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Textures/MirrorOn.png");
            if (!mirror.offIcon || !mirror.onIcon) throw new Exception("Missing mirror icons");
            button.sharedMaterial.mainTexture = mirror.offIcon;
            mirror.size = new Vector2(wall.size.z,wall.size.y);
            mirror.bedZone = new Vector4(mattress.min.z-.05f, mattress.max.z+.05f,
                                          mattress.max.y-.12f, mattress.max.y+.25f);
            mirror.reflection = PaintedQuad(root.transform,"Reflection","WallMirror","Langley/WallMirror");
            mirror.ripple = PaintedQuad(root.transform,"Ripple","PalmRipple","Langley/PalmRipple");
            foreach (var surface in new[] { mirror.reflection, mirror.ripple })
            {
                surface.transform.localScale = new Vector3(mirror.size.x,mirror.size.y,1);
                surface.transform.localPosition = Vector3.back * (surface == mirror.reflection ? .002f : .003f);
                surface.gameObject.layer = LayerMask.NameToLayer("Water");
                surface.gameObject.SetActive(false);
            }
            var sdk = mirror.reflection.gameObject.AddComponent<VRCMirrorReflection>();
            var settings = new SerializedObject(sdk);
            settings.FindProperty("customShader").objectReferenceValue = Shader.Find("Langley/WallMirror");
            settings.ApplyModifiedPropertiesWithoutUndo();
            sdk.m_DisablePixelLights = true;
            sdk.TurnOffMirrorOcclusion = true;
            sdk.m_ReflectLayers = ~LayerMask.GetMask("Water","PlayerLocal","UiMenu","InternalUI","UI");
            UdonSharpEditorUtility.CopyProxyToUdon(mirror);
            EditorUtility.SetDirty(mirror);
            var udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(mirror);
            udon.interactText = "打开镜子";
            udon.proximity = 2.4f;
            EditorUtility.SetDirty(udon);
            Debug.Log($"Mirror wall {wall} mattress {mattress} zone {mirror.bedZone:F4} button {FindMesh(geometry,"DuvetButton").bounds:F5}");
            EditorSceneManager.MarkSceneDirty(scene);
            AssetDatabase.SaveAssets();
            if (!EditorSceneManager.SaveScene(scene)) throw new Exception("Cannot save mirror");
        }
    }
}
