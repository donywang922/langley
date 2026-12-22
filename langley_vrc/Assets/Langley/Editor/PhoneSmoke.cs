using System;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string PhoneTest = "Langley.TestPhone";
        static int phoneStep, phoneFrame;
        static double phoneDeadline;
        static Vector3 initial, phoneTarget, released;
        static float lowerLength, upperLength;

        public static void TestPhone()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(PhoneTest,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumePhone()
        {
            if (!SessionState.GetBool(PhoneTest,false)) return;
            SessionState.EraseBool(PhoneTest);
            phoneDeadline = EditorApplication.timeSinceStartup + 100;
            EditorApplication.update += ExercisePhone;
        }

        static void ExercisePhone()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > phoneDeadline) throw new TimeoutException("Phone test");
                if (!EditorApplication.isPlaying || Time.time < 3 || Time.frameCount == phoneFrame || Networking.LocalPlayer == null) return;
                phoneFrame = Time.frameCount;
                var grip = GameObject.Find("Phone grip").transform;
                var u = grip.GetComponent<UdonBehaviour>();
                var lower = GameObject.Find("P_BoomLower Joint").transform;
                var upper = GameObject.Find("P_BoomUpper Joint").transform;
                var head = GameObject.Find("P_BoomHead Joint").transform;
                Vector3 point = head.TransformPoint((Vector3)u.GetProgramVariable("gripOffset"));
                float a = Vector3.Distance(lower.position, upper.position);
                float b = Vector3.Distance(upper.position, head.position);
                void Check(bool pass)
                {
                    if (!pass) throw new Exception($"Phone step {phoneStep} grip {grip.position:F5} head {point:F5} lengths {a}, {b}");
                }
                void Photo(string file)
                {
                    var camera = new GameObject("Phone preview").AddComponent<Camera>();
                    CaptureView(camera,new Vector3(1.29f,1.34f,.82f),new Vector3(.41f,.97f,1.02f),47,file);
                    UnityEngine.Object.Destroy(camera.gameObject);
                }
                if (phoneStep > 0) Check(Mathf.Abs(a-lowerLength)<.0001f && Mathf.Abs(b-upperLength)<.0001f);
                switch (phoneStep)
                {
                    case 0:
                        initial = grip.position;
                        lowerLength = a;
                        upperLength = b;
                        Photo("phone-rest.jpg");
                        u.OnPickup();
                        break;
                    case 2:
                        Check(Vector3.Distance(point,initial)<.001f);
                        grip.position = phoneTarget = initial + new Vector3(.24f,.13f,.08f);
                        break;
                    case 4:
                        Check(Vector3.Distance(point,phoneTarget)<.002f);
                        Photo("phone-drag.jpg");
                        grip.position = initial + Vector3.back*2;
                        break;
                    case 6:
                        Check(Vector3.Distance(head.position,lower.position) > a+b-.01f);
                        released = point;
                        u.OnDrop();
                        break;
                    case 9:
                        Check(Vector3.Distance(grip.position,released)<.001f && Vector3.Distance(point,released)<.001f);
                        Debug.Log("Phone IK passed: pickup, lateral drag, reach limit, release");
                        EditorApplication.update -= ExercisePhone;
                        EditorApplication.Exit(0);
                        break;
                }
                phoneStep++;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= ExercisePhone;
                EditorApplication.Exit(1);
            }
        }
    }
}
