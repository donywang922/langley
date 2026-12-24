using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string ChairTestKey="Langley.TestChair";
        static int chairStep, chairFrame;
        static double chairDeadline;
        static float chairTime, maxSway;
        static Vector3 chairStart;

        public static void TestChair()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(ChairTestKey,true);
            EditorApplication.isPlaying=true;
        }

        [InitializeOnLoadMethod]
        static void ResumeChair()
        {
            if (!SessionState.GetBool(ChairTestKey,false)) return;
            SessionState.EraseBool(ChairTestKey);
            chairDeadline=EditorApplication.timeSinceStartup+145;
            chairTime=3;
            EditorApplication.update+=ExerciseChair;
        }

        static float Sway(RenderTexture state)
        {
            var prev=RenderTexture.active;
            var tex = new Texture2D(state.width,state.height,TextureFormat.RGBAFloat,false,true);
            try
            {
                RenderTexture.active=state;
                tex.ReadPixels(new Rect(0,0,state.width,state.height),0,0);
                float peak=0;
                foreach (Color c in tex.GetPixels())
                {
                    float d=Mathf.Sqrt(c.r*c.r+c.g*c.g);
                    if (!(d<=.078f)) throw new Exception("Invalid throw displacement "+d);
                    peak=Mathf.Max(peak,d);
                }
                return peak;
            }
            finally
            {
                RenderTexture.active=prev;
                UnityEngine.Object.DestroyImmediate(tex);
            }
        }

        static void ExerciseChair()
        {
            try
            {
                if (EditorApplication.timeSinceStartup>chairDeadline) throw new TimeoutException("Chair step "+chairStep);
                if (!EditorApplication.isPlaying || Time.time<chairTime || chairFrame==Time.frameCount || Networking.LocalPlayer==null) return;
                chairFrame=Time.frameCount;
                var grip=GameObject.Find(ChairGrip).transform;
                var u=grip.GetComponent<UdonBehaviour>();
                var root=GameObject.Find(ChairName).transform;
                var seat=root.Find("Swivel");
                var mat=seat.Find("BunnyThrow").GetComponent<Renderer>().sharedMaterial;
                var motion=(RenderTexture)mat.GetTexture("_Motion");
                float sway=Sway(motion);
                maxSway=Mathf.Max(maxSway,sway);
                var lamp=GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
                void Check(bool ok,string label)
                {
                    if(!ok) throw new Exception($"Chair step {chairStep} {label} at {root.position:F5}, sway {maxSway:F5}");
                }
                Debug.Log($"Chair test {chairStep} at {root.position:F4}, yaw {seat.eulerAngles.y:F2}, sway {sway:F5}");
                chairTime=Time.time+.4f;
                switch (chairStep)
                {
                    case 0:
                        chairStart=root.position;
                        var geometry=GameObject.Find("Room Geometry").transform;
                        var oldVinsetto = geometry.GetComponentsInChildren<MeshRenderer>(true).FirstOrDefault(r => r.name == "P_Vinsetto");
                        Check(!oldVinsetto || !oldVinsetto.enabled || !oldVinsetto.gameObject.activeInHierarchy,"static duplicate");
                        Check(seat.Find("Carpet contact").GetComponent<MeshFilter>().sharedMesh,"contact");
                        Check(seat.GetComponentsInChildren<MeshRenderer>().Length==3,"moving parts");
                        Check(grip.GetComponent<VRC_Pickup>().pickupable && grip.GetComponent<BoxCollider>().enabled,"pickup");
                        Check(mat.GetTexture("_Pile") && mat.FindPass("FibreTips")>=0,"fleece material");
                        Check(sway<.0001f,"rest");
                        u.OnPickup();
                        grip.position+=new Vector3(0,.36f,.45f);
                        chairTime=Time.time+.12f;
                        break;
                    case 1:
                        var moving=new GameObject("Moving fleece preview").AddComponent<Camera>();
                        CaptureView(moving,root.position+new Vector3(.32f,1.28f,1.39f),root.position+new Vector3(0,.87f,.394f),46,"chair_throw/fleece/moving.jpg");
                        UnityEngine.Object.Destroy(moving.gameObject);
                        Check(root.position.z>chairStart.z+.03f && Mathf.Abs(root.position.y-chairStart.y)<.0001f,"drag on floor");
                        break;
                    case 2:
                        Check(Mathf.Abs(root.position.z-chairStart.z-.45f)<.002f && maxSway>.0005f,"travel and inertia");
                        grip.position+=Vector3.right*.8f;
                        break;
                    case 3:
                        Check(root.position.x>1.03f && root.position.x<1.12f,"bed");
                        grip.position+=Vector3.left*1.1f;
                        chairTime+=.3f;
                        break;
                    case 4:
                        Check(root.position.x>.82f && root.position.x<.96f,"sewing desk");
                        grip.position+=Vector3.back*1.3f;
                        chairTime+=.4f;
                        break;
                    case 5:
                        Check(root.position.z>.994f && root.position.z<1.03f,"computer desk");
                        grip.position+=new Vector3(.18f,0,.585f);
                        chairTime+=.25f;
                        break;
                    case 6:
                        grip.rotation=Quaternion.Euler(0,85,0);
                        chairTime+=.3f;
                        break;
                    case 7:
                        Check(Mathf.Abs(Mathf.DeltaAngle(seat.eulerAngles.y,85))<.1f && root.eulerAngles.y==0,"swivel");
                        u.OnPickupUseDown();
                        chairTime+=.55f;
                        break;
                    case 8:
                        u.OnPickupUseUp();
                        Check(seat.eulerAngles.y>130,"trigger");
                        u.OnDrop();
                        var camera=new GameObject("Chair test preview").AddComponent<Camera>();
                        CaptureView(camera,new Vector3(1.36f,1.13f,3.33f),root.position+Vector3.up*.57f,51,"chair_throw/turned.jpg");
                        UnityEngine.Object.Destroy(camera.gameObject);
                        lamp.Interact();
                        break;
                    case 9:
                        Check(mat.GetFloat("_Light")<.1f,"night");
                        Check(Vector3.Distance(grip.position,seat.TransformPoint((Vector3)u.GetProgramVariable("headrest")))<.001f,"release");
                        lamp.Interact();
                        chairTime+=3.2f;
                        break;
                    case 10:
                        Check(mat.GetFloat("_Light")>.99f && sway<.0005f,"day/reset");
                        u.OnPickup();
                        grip.rotation=Quaternion.identity;
                        chairTime+=.62f;
                        break;
                    case 11:
                        grip.position+=Vector3.right*.3f;
                        break;
                    case 12:
                        grip.position+=Vector3.forward*2.4f;
                        chairTime+=1.2f;
                        break;
                    case 13:
                        Check(root.position.z>2.93f && root.position.z<3.01f,"aisle and wardrobe");
                        grip.position+=Vector3.right*2.7f;
                        chairTime+=1.25f;
                        break;
                    case 14:
                        Check(root.position.x>2.7f && root.position.x<2.75f,"wall");
                        u.OnDrop();
                        Debug.Log($"Chair test passed. Peak displacement {maxSway:F5} m");
                        EditorApplication.update-=ExerciseChair;
                        EditorApplication.Exit(0);
                        break;
                }
                ++chairStep;
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update-=ExerciseChair;
                EditorApplication.Exit(1);
            }
        }
    }
}
