using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.SDK3.Components;
using VRC.SDKBase;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        static void SetupPhone(Transform geometry)
        {
            const string path = Root + "/PhoneStand.asset";
            if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(path))
            {
                var asset = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                asset.sourceCsScript = AssetDatabase.LoadAssetAtPath<MonoScript>(Root+"/PhoneStand.cs");
                asset.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                AssetDatabase.CreateAsset(asset,path);
                AssetDatabase.SaveAssets();
                UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            }

            var stand = FindMesh(geometry,"P_Boom");
            var meshes = AssetDatabase.LoadAssetAtPath<GameObject>(RoomImport.MeshDirectory+"PhoneStand.fbx")
                .GetComponentsInChildren<MeshFilter>().ToDictionary(f => f.name, f => f.sharedMesh);
            var clamp = stand.GetComponent<MeshFilter>();
            clamp.sharedMesh = meshes["P_BoomClamp"];
            PrefabUtility.RecordPrefabInstancePropertyModifications(clamp);

            var grip = GameObject.Find("Phone grip");
            if (!grip)
            {
                grip = new GameObject("Phone grip",typeof(BoxCollider),typeof(Rigidbody),typeof(VRCPickup));
                grip.AddUdonSharpComponent<PhoneStand>();
            }
            var rig = grip.GetComponent<PhoneStand>();
            Transform Part(string suffix, float y, float z)
            {
                string key = "P_Boom"+suffix;
                var joint = geometry.Find(key+" Joint");
                if (!joint)
                {
                    joint = new GameObject(key+" Joint").transform;
                    joint.SetParent(geometry,false);
                    new GameObject(key,typeof(MeshFilter),typeof(MeshRenderer)).transform.SetParent(joint,false);
                }
                joint.position = stand.transform.position + new Vector3(-.0019f,y,z);
                var mesh = joint.GetChild(0);
                mesh.position = stand.transform.position;
                mesh.GetComponent<MeshFilter>().sharedMesh = meshes[key];
                var r = mesh.GetComponent<MeshRenderer>();
                r.sharedMaterial = stand.sharedMaterial;
                r.receiveGI = ReceiveGI.LightProbes;
                r.allowOcclusionWhenDynamic = false;
                return joint;
            }
            rig.swivel = Part("Pivot",.224f,.2472f);
            rig.lower = Part("Lower",.224f,.2472f);
            rig.upper = Part("Upper",.5058f,.1324f);
            rig.head = Part("Head",.3148f,-.1647f);
            rig.gripOffset = new Vector3(.0047f,.1205f,-.0865f);
            grip.transform.position = rig.head.position + rig.gripOffset;
            grip.layer = LayerMask.NameToLayer("Pickup");
            grip.GetComponent<BoxCollider>().size = new Vector3(.079f,.116f,.151f);
            var body = grip.GetComponent<Rigidbody>();
            body.useGravity = false;
            body.isKinematic = true;
            var pickup = grip.GetComponent<VRCPickup>();
            pickup.proximity = 1.5f;
            pickup.InteractionText = "拖动手机架";
            pickup.AutoHold = VRC_Pickup.AutoHoldMode.No;
            UdonSharpEditorUtility.CopyProxyToUdon(rig);
            EditorUtility.SetDirty(rig);
            EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(rig));
        }
    }
}
