using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string PrismTest="Langley.TestPrism";
        static double prismDeadline;
        static float checkAfter;
        static int stage;
        static Vector3 rest;

        public static void TestPrism()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            InspectPrism();
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool(PrismTest,true);
            EditorApplication.isPlaying=true;
        }

        [InitializeOnLoadMethod]
        static void ResumePrism()
        {
            if (!SessionState.GetBool(PrismTest,false)) return;
            SessionState.EraseBool(PrismTest);
            prismDeadline=EditorApplication.timeSinceStartup+110;
            checkAfter=3;
            stage=0;
            EditorApplication.update+=ExercisePrism;
        }

        static void ExercisePrism()
        {
            try
            {
                if (EditorApplication.timeSinceStartup>prismDeadline) throw new TimeoutException("Prism "+stage);
                if (!EditorApplication.isPlaying || Time.time<checkAfter || Networking.LocalPlayer==null) return;
                var g=GameObject.Find(PrismName);
                var body=g.GetComponent<Rigidbody>();
                var beams=g.transform.Find("Caustics").gameObject;
                var glassRenderer = g.transform.Find("Glass").GetComponent<Renderer>();
                var mat = glassRenderer.sharedMaterial;
                var mpb = new MaterialPropertyBlock();
                glassRenderer.GetPropertyBlock(mpb);
                float lightVal = mpb.isEmpty ? mat.GetFloat("_Light") : mpb.GetFloat("_Light");
                var lights=GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
                void Check(bool ok,string label)
                {
                    if (!ok) throw new Exception($"Prism {stage} {label}, {body.position:F5}, light {lightVal}");
                }
                Debug.Log($"Prism step {stage} {body.position:F5} light {lightVal}");
                switch(stage++)
                {
                    case 0:
                        rest=body.position;
                        Check(Mathf.Abs(rest.y-.740f)<.002f && beams.activeSelf,"table support");
                        Check(g.GetComponent<VRC_Pickup>().pickupable && g.GetComponent<BoxCollider>().enabled,"pickup");
                        lights.Interact();
                        break;
                    case 1:
                        Check(!beams.activeSelf && lightVal==0,"night");
                        lights.Interact();
                        break;
                    case 2:
                        Check(beams.activeSelf && lightVal>.99f,"day");
                        body.isKinematic=true;
                        g.transform.SetPositionAndRotation(new Vector3(.84f,.59f,.29f),Quaternion.Euler(20,52,10));
                        break;
                    case 3:
                        Check(!beams.activeSelf,"blocked under desk");
                        g.transform.position=new Vector3(1.42f,1.35f,1.78f);
                        break;
                    case 4:
                        Check(beams.activeSelf,"unblocked");
                        g.transform.SetPositionAndRotation(rest+Vector3.up*.08f,Quaternion.identity);
                        Physics.SyncTransforms();
                        body.isKinematic=false;
                        break;
                    case 5:
                        Check(Mathf.Abs(body.position.y-rest.y)<.002f,"drop");
                        Debug.Log("Verified prism support, pickup configuration, room switch, occlusion and drop");
                        EditorApplication.update-=ExercisePrism;
                        EditorApplication.Exit(0);
                        break;
                }
                checkAfter=Time.time+.82f;
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update-=ExercisePrism;
                EditorApplication.Exit(1);
            }
        }
    }
}
