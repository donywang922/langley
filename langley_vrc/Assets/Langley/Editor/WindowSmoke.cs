using System;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string WindowTestKey = "Langley.WindowTest";
        static int windowStep, nextWindowFrame;
        static double windowDeadline;
        static float windowTime;
        static bool windowVR;
        static Vector3 windowEye = new Vector3(.74f,1.5f,1.42f);

        public static void TestWindow()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(WindowTestKey,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumeWindow()
        {
            if (!SessionState.GetBool(WindowTestKey,false)) return;
            SessionState.EraseBool(WindowTestKey);
            windowDeadline = EditorApplication.timeSinceStartup + 150;
            windowTime = 3;
            EditorApplication.update += ExerciseWindow;
        }

        static void ExerciseWindow()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > windowDeadline) throw new TimeoutException("Window " + windowStep);
                // A synchronous camera readback can consume the whole time delay.
                // Allow both behaviours to see each other's PostLateUpdate first.
                if (!EditorApplication.isPlaying || Time.time < windowTime || Time.frameCount < nextWindowFrame || Networking.LocalPlayer == null) return;
                nextWindowFrame = Time.frameCount + 3;
                windowTime = Time.time + .15f;
                var lift = GameObject.Find(BlindGrip).GetComponent<UdonBehaviour>();
                var handle = GameObject.Find(SashGrip).GetComponent<UdonBehaviour>();
                var lamp = GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
                var blades = (Renderer)lift.GetProgramVariable("blades");
                var moving = (Material)lift.GetProgramVariable("moving");
                var sound = (AudioSource)lift.GetProgramVariable("clatter");
                var rain = (AudioSource)handle.GetProgramVariable("rain");
                var filter = rain.GetComponent<AudioLowPassFilter>();
                var hinge = (Transform)handle.GetProgramVariable("hinge");
                var lever = (Transform)handle.GetProgramVariable("lever");
                var box = handle.GetComponent<BoxCollider>();
                var angle = Quaternion.Angle(hinge.localRotation, Quaternion.identity);
                float height = moving.GetFloat("_Lift");
                void Check(bool ok, string label)
                {
                    if (!ok) throw new Exception($"Window step {windowStep-1} failed: {label}, box={box.enabled} point={handle.transform.position:F4} lever={lever.position:F4}");
                }
                void Reachable(UdonBehaviour grip, Vector3 eye, bool aimAtLever = false)
                {
                    Physics.SyncTransforms();
                    var pickup = grip.GetComponent<VRC_Pickup>();
                    var ray = new Ray(eye, (aimAtLever ? lever.position : grip.transform.position) - eye);
                    Check(pickup.pickupable && !string.IsNullOrEmpty(pickup.InteractionText), "pickup prompt");
                    bool hit = Physics.Raycast(ray, out RaycastHit h, pickup.proximity, ~(1 << 10));
                    Check(hit && h.collider.gameObject == grip.gameObject, grip.name + " obstructed by " + h.collider);
                }
                void Projected()
                {
                    var point = handle.transform.position;
                    Check(Mathf.Abs(point.x+.034f)<.001f && lever.position.x < point.x,"indoor plane");
                    if (windowVR)
                        Check(Mathf.Abs(point.y-lever.position.y)<.001f && Mathf.Abs(point.z-lever.position.z)<.001f,"VR projection");
                    else
                        Check(Vector3.Cross(point-windowEye,(lever.position-windowEye).normalized).magnitude<.001f,"eye projection");
                    Reachable(handle,windowEye,!windowVR);
                }
                void Photo(string key, Vector3 pos, Vector3 target, float fov)
                {
                    var cam = new GameObject("Window photo").AddComponent<Camera>();
                    CaptureView(cam,pos,target,fov,"window_sill/triple/" + key + ".jpg");
                    UnityEngine.Object.Destroy(cam.gameObject);
                }
                void Overview(string key) => Photo(key,new Vector3(1.42f,1.43f,1.64f),new Vector3(0,1.38f,1.805f),60);
                Debug.Log($"Window test {windowStep}: lift={height:F3} angle={angle:F2} volume={rain.volume:F3} cutoff={filter.cutoffFrequency:F0} playing={rain.isPlaying}");
                switch (windowStep++)
                {
                    case 0:
                        Check(!box.enabled && !rain.isPlaying && rain.volume == 0 && angle < .01f, "closed");
                        Check(hinge.gameObject.activeInHierarchy && !((Renderer)handle.GetProgramVariable("oldGlass")).enabled,"glass replacement");
                        Check(FindMesh(GameObject.Find("Room Geometry").transform,"WindowSill").GetComponent<MeshCollider>().enabled,"sill");
                        Check(hinge.Find("WindowLeaf").GetComponent<Renderer>().bounds.max.x < -.056f, "lever behind slats");
                        Check(lever.parent==hinge && hinge.parent.GetComponentsInChildren<MeshRenderer>().Length==4,"sash and panes");
                        VRCPlayerApi._IsUserInVR += p => windowVR;
                        VRCPlayerApi._GetTrackingData += (p,t) => new VRCPlayerApi.TrackingData(windowEye, Quaternion.LookRotation(Vector3.left));
                        Reachable(lift,new Vector3(.71f,1.51f,1.31f));
                        Overview("closed");
                        lift.OnPickup();
                        lift.transform.position += new Vector3(.12f,.55f,.08f);
                        break;
                    case 1:
                        lift.OnDrop();
                        Check(Mathf.Abs(height-.55f)<.001f && blades.sharedMaterial == moving,"lift");
                        Check(box.enabled,"handle unlock");
                        Check(sound.clip.name.StartsWith("Blinds_Raise") && Mathf.Abs(lift.transform.position.x-.005f)<.001f,"lift sound and snap");
                        Projected();
                        Overview("half-lift");
                        Photo("handle",new Vector3(.32f,1.12f,1.31f),lever.position,38);
                        handle.OnPickup();
                        handle.transform.position += Vector3.left*.16f;
                        break;
                    case 2:
                        handle.OnDrop();
                        Check(Mathf.Abs(angle-34)<.1f && rain.isPlaying && rain.loop && rain.volume>.3f && rain.volume<.4f,"half opening");
                        Check(Mathf.Abs(filter.cutoffFrequency-2656)<5,"half filter");
                        Projected();
                        Photo("ajar",new Vector3(.58f,1.18f,1.56f),new Vector3(-.21f,1.035f,1.29f),48);
                        break;
                    case 3:
                        Check(Mathf.Abs(angle-34)<.1f && lever.position.x < -.34f,"hold");
                        handle.OnPickup();
                        handle.transform.position += Vector3.back*.16f;
                        lift.OnPickup();
                        lift.transform.position += Vector3.up;
                        break;
                    case 4:
                        handle.OnDrop();
                        lift.OnDrop();
                        Check(Mathf.Abs(height-1.041f)<.001f && Mathf.Abs(angle-68)<.1f,"upper stops");
                        Check(rain.volume==.5f && Mathf.Abs(filter.cutoffFrequency-16800)<5,"full rain");
                        Reachable(lift,new Vector3(.71f,1.51f,1.31f));
                        Projected();
                        Check(lever.position.x < -.54f,"sash moved outside");
                        Overview("open");
                        windowEye = new Vector3(.82f,1.55f,1.61f);
                        lamp.Interact();
                        break;
                    case 5:
                        Check(blades.sharedMaterial==moving && moving.GetFloat("_Dark")==1 && rain.isPlaying,"night");
                        Projected();
                        Overview("night");
                        windowVR=true;
                        lift.OnPickup();
                        lift.transform.position += Vector3.down*2;
                        break;
                    case 6:
                        lift.OnDrop();
                        Check(height==0 && !box.enabled && sound.clip.name.StartsWith("Blinds_Lower"),"lower");
                        Check(blades.sharedMaterial==(Material)lift.GetProgramVariable("night") && rain.isPlaying,"independent rain");
                        lamp.Interact();
                        lift.OnPickup();
                        lift.transform.position += Vector3.up*.46f;
                        break;
                    case 7:
                        lift.OnDrop();
                        Check(box.enabled && moving.GetFloat("_Dark")==0,"day");
                        Projected();
                        handle.OnPickup();
                        handle.transform.position += Vector3.up*.23f;
                        break;
                    case 8:
                        Check(Mathf.Abs(angle-68)<.1f,"vertical movement ignored");
                        handle.transform.position += Vector3.forward*.21f;
                        break;
                    case 9:
                        handle.OnDrop();
                        Check(angle<.01f && !rain.isPlaying && rain.volume==0 && filter.cutoffFrequency<421,"silent");
                        Projected();
                        lift.OnPickup();
                        lift.transform.position += Vector3.up;
                        break;
                    case 10:
                        lift.OnDrop();
                        Overview("three-panes");
                        handle.OnPickup();
                        handle.transform.position += Vector3.left*.24f;
                        break;
                    case 11:
                        handle.OnDrop();
                        Check(Mathf.Abs(angle-51)<.1f && rain.isPlaying, "VR outward push");
                        Projected();
                        handle.OnPickup();
                        handle.transform.position += Vector3.right*.27f;
                        break;
                    case 12:
                        handle.OnDrop();
                        Check(angle<.01f && !rain.isPlaying, "VR inward pull");
                        Projected();
                        lift.OnPickup();
                        lift.transform.position += Vector3.down*1.1f;
                        break;
                    case 13:
                        lift.OnDrop();
                        Check(height==0 && !box.enabled && blades.sharedMaterial==(Material)lift.GetProgramVariable("day"),"restore closed day");
                        Check(!rain.isPlaying && rain.volume==0, "rain stays stopped");
                        Debug.Log("Window interaction tests passed");
                        EditorApplication.update -= ExerciseWindow;
                        EditorApplication.Exit(0);
                        break;
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= ExerciseWindow;
                EditorApplication.Exit(1);
            }
        }
    }
}
