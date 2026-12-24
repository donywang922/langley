using System;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string MirrorTestKey = "Langley.MirrorTest";
        static double mirrorDeadline;
        static int mirrorStep, mirrorFrame;
        static bool testVR, fist, noFingers;
        static Vector3 palmL, palmR;
        static readonly Vector3 touchPoint = new Vector3(3.134f,1.33f,1.43f);

        public static void TestMirror()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(MirrorTestKey,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumeMirror()
        {
            if (!SessionState.GetBool(MirrorTestKey,false)) return;
            SessionState.EraseBool(MirrorTestKey);
            mirrorDeadline = EditorApplication.timeSinceStartup + 150;
            EditorApplication.update += ExerciseMirror;
        }

        static Vector3 MirrorBone(VRCPlayerApi player, HumanBodyBones bone)
        {
            if (noFingers) return Vector3.zero;
            string key = bone.ToString();
            Vector3 hand = key.StartsWith("Left") ? palmL : palmR;
            if (key.EndsWith("Hand")) return hand - Vector3.up*.052f;
            if (key.EndsWith("Proximal")) return hand + Vector3.up*.028f;
            if (key.EndsWith("Distal")) return hand + (fist ? Vector3.left*.04f : Vector3.up*.087f);
            return Vector3.zero;
        }

        static void ExerciseMirror()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > mirrorDeadline) throw new TimeoutException("Mirror " + mirrorStep);
                if (!EditorApplication.isPlaying || Time.time < 3 || Time.frameCount < mirrorFrame || Networking.LocalPlayer == null) return;
                var controller = GameObject.Find(MirrorRoot).GetComponentInChildren<UdonBehaviour>();
                var duvet = GameObject.Find(DuvetRoot).GetComponent<UdonBehaviour>();
                var button = (Renderer)duvet.GetProgramVariable("button");
                var mirror = (Renderer)controller.GetProgramVariable("reflection");
                var ring = (Renderer)controller.GetProgramVariable("ripple");
                var glass = mirror.sharedMaterial;
                bool lit = mirror.gameObject.activeInHierarchy;
                bool circle = ring.gameObject.activeInHierarchy;
                var mpb = new MaterialPropertyBlock();
                mirror.GetPropertyBlock(mpb);
                float sweep = mpb.isEmpty ? glass.GetFloat("_Sweep") : mpb.GetFloat("_Sweep");
                float radius = glass.GetFloat("_Radius") * sweep;
                var touch = ring.sharedMaterial.GetVector("_Touch");
                var origin = glass.GetVector("_Origin");
                void Check(bool ok,string label)
                {
                    if (!ok) throw new Exception($"Mirror test {mirrorStep-1} failed: {label}");
                }
                void Photo(string key,Vector3 eye,Vector3 target,float fov)
                {
                    var cam = new GameObject("Mirror check").AddComponent<Camera>();
                    cam.enabled = false;
                    cam.cullingMask &= ~LayerMask.GetMask("InternalUI", "UiMenu", "UI");
                    CaptureView(cam,eye,target,fov,"mirror/" + key + ".jpg");
                    UnityEngine.Object.Destroy(cam.gameObject);
                }
                void Room(string key) => Photo(key,new Vector3(.91f,1.42f,2.08f),new Vector3(3.14f,1.16f,1.83f),69);
                var centre = controller.transform.position;
                void Switch(bool on)
                {
                    var icon = controller.GetComponent<Renderer>();
                    Check(icon.sharedMaterial.mainTexture.name == (on ? "MirrorOn" : "MirrorOff"), "mirror ink");
                    Check(controller.interactText == (on ? "关闭镜子" : "打开镜子"), "mirror prompt");
                    Check(Mathf.Abs(centre.x-3.14f)<.006f && Mathf.Abs(centre.y-button.bounds.center.y)<.001f,"wall placement");
                    foreach (var from in new[] { new Vector3(2.34f,.82f,.56f), new Vector3(1.72f,1.52f,1.24f) })
                        Check(Physics.Raycast(from,centre-from,out var first,controller.proximity,~(1<<10),QueryTriggerInteraction.Collide)
                            && first.collider.gameObject==controller.gameObject,"mirror button blocked " + first.collider);
                    Photo(on ? "switch-on" : "switch-off",centre+new Vector3(-.28f,.045f,.052f),centre,30);
                }
                void Corner(string key) => Photo(key,new Vector3(2.33f,1.11f,1.13f),new Vector3(3.08f,.96f,.37f),55);
                void Icon(bool flat)
                {
                    var icon = button.sharedMaterial.mainTexture;
                    Check(icon && icon.name == (flat ? "DuvetFold" : "DuvetSpread"),"button texture");
                    Check(((Material)duvet.GetProgramVariable("solver")).GetFloat("_Flat") == (flat ? 1 : 0),"button state");
                    Check(duvet.interactText == (flat ? "收拢被子" : "铺开被子"),"interaction prompt " + duvet.interactText);
                    Photo(icon.name,new Vector3(2.68f,.93f,.32f),button.bounds.center,34);
                }
                Debug.Log($"Mirror test {mirrorStep}: frame {Time.frameCount}, lit={lit} ripple={circle} touch={touch:F3} origin={origin:F3} radius={radius:F3}");
                int frames = 4;
                switch (mirrorStep++)
                {
                    case 0:
                        Time.captureFramerate = 30;
                        Check(!lit && !circle,"idle");
                        Check(!FindMesh(GameObject.Find("Room Geometry").transform,"DuvetButton").enabled,"old button");
                        var eye = new Vector3(2.3f,1.2f,1.25f);
                        Check(Physics.Raycast(eye,button.bounds.center-eye,out var hit,2.4f,~(1<<10),QueryTriggerInteraction.Collide)
                            && hit.collider.gameObject == duvet.gameObject,"button blocked " + hit.collider);
                        Icon(false);
                        duvet.Interact();
                        VRCPlayerApi._IsUserInVR += p => testVR;
                        VRCPlayerApi._GetTrackingData += (p,t) => new VRCPlayerApi.TrackingData(
                            t == VRCPlayerApi.TrackingDataType.LeftHand ? palmL :
                            t == VRCPlayerApi.TrackingDataType.RightHand ? palmR : eye, Quaternion.identity);
                        VRCPlayerApi._GetBonePosition += MirrorBone;
                        palmR = touchPoint;
                        break;
                    case 1:
                        Check(!circle && !lit,"desktop");
                        Icon(true);
                        duvet.Interact();
                        testVR = true;
                        palmR.y = .62f;
                        break;
                    case 2:
                        Check(!circle && !lit,"bed guard");
                        palmR = touchPoint;
                        fist = true;
                        break;
                    case 3:
                        Check(!circle,"fist");
                        fist = false;
                        break;
                    case 4:
                        Check(circle && !lit,"open fingers");
                        palmR.x += .05f;
                        frames = 36;
                        break;
                    case 5:
                        Check(!circle && !lit,"early pressure");
                        palmR = Vector3.zero;
                        break;
                    case 6:
                        palmR = touchPoint;
                        frames = 18;
                        break;
                    case 7:
                        Check(circle && !lit && touch.w > .4f && touch.w < .85f,"charging");
                        Photo("ripple",new Vector3(2.44f,1.4f,1.49f),palmR,49);
                        frames = 17;
                        break;
                    case 8:
                        Check(circle && !lit && touch.w == 1,"hold without push");
                        Photo("ready",new Vector3(2.44f,1.4f,1.49f),palmR,49);
                        palmR.x += .05f;
                        frames = 9;
                        break;
                    case 9:
                        Check(lit && !circle && origin.z == 1 && Mathf.Abs(origin.x-palmR.z)<.001f &&
                            Mathf.Abs(origin.y-palmR.y)<.001f && radius > .2f && radius < 2,"show from palm");
                        Check(glass.shader.name=="Langley/WallMirror" && mirror.GetComponent<VRC_MirrorReflection>().isActiveAndEnabled,"SDK mirror");
                        Room("opening");
                        frames = 38;
                        break;
                    case 10:
                        Check(lit && !circle && radius > 2.6f,"full wall and release latch");
                        Room("open");
                        palmR = Vector3.zero;
                        break;
                    case 11:
                        noFingers = true;
                        palmL = new Vector3(3.13f,.61f,2.73f);
                        frames = 35;
                        break;
                    case 12:
                        Check(lit && circle && touch.w == 1,"left controller beyond mattress");
                        palmL.x += .06f;
                        frames = 9;
                        break;
                    case 13:
                        Check(lit && !circle && origin.z == -1 && Mathf.Abs(origin.x-palmL.z)<.001f && radius < 2,"hide from opposite palm");
                        Room("closing");
                        frames = 34;
                        break;
                    case 14:
                        Check(!lit && !circle,"reflection camera stopped");
                        Room("off");
                        Check(button.sharedMaterial.mainTexture.name=="DuvetSpread","restore duvet");
                        palmL = Vector3.zero;
                        GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>().Interact();
                        break;
                    case 15:
                        Check(!FindMesh(GameObject.Find("Room Geometry").transform,"DuvetButton").enabled,"night key");
                        Photo("ink-night",new Vector3(2.68f,.93f,.32f),button.bounds.center,34);
                        noFingers = false;
                        palmL = touchPoint;
                        frames = 35;
                        break;
                    case 16:
                        Check(circle && touch.w == 1,"left hand armed");
                        palmL.x += .015f;
                        break;
                    case 17:
                        Check(!lit && circle,"slight drift");
                        palmL.x += .04f;
                        frames = 36;
                        break;
                    case 18:
                        Check(lit && !circle && origin.z == 1 && radius > 2.6f,"second opening");
                        Check(controller.GetComponent<Renderer>().sharedMaterial.GetFloat("_Intensity") < .05f,"dim switch with room");
                        Photo("switch-night",centre+new Vector3(-.28f,.045f,.052f),centre,30);
                        Room("night");
                        GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>().Interact();
                        palmL = Vector3.zero;
                        break;
                    case 19:
                        Check(lit && !circle,"day after night");
                        Check(controller.GetComponent<Renderer>().sharedMaterial.GetFloat("_Intensity") > .5f,"day switch");
                        Switch(true);
                        testVR = false;
                        controller.Interact();
                        frames = 6;
                        break;
                    case 20:
                        Check(lit && origin.z == -1 && radius > .15f && radius < 1.6f,"button hide");
                        Check(Mathf.Abs(origin.x-centre.z)<.001f && Mathf.Abs(origin.y-centre.y)<.001f,"hide from button");
                        controller.Interact(); // Ignore double clicks during the wave.
                        frames = 30;
                        break;
                    case 21:
                        Check(!lit && !circle,"closed by desktop button");
                        Switch(false);
                        Corner("wall-button");
                        controller.Interact();
                        frames = 3;
                        break;
                    case 22:
                        Check(lit && origin.z == 1 && radius > .05f && radius < 1,"button show");
                        Check(Mathf.Abs(origin.x-centre.z)<.001f && Mathf.Abs(origin.y-centre.y)<.001f,"show from button");
                        Corner("from-button");
                        frames = 32;
                        break;
                    case 23:
                        Check(lit && radius > 3.7f,"full mirror from button");
                        Corner("wall-on");
                        testVR = true;
                        controller.Interact();
                        frames = 35;
                        break;
                    case 24:
                        Check(!lit && !circle && button.sharedMaterial.mainTexture.name=="DuvetSpread","VR button and independent duvet");
                        Debug.Log("Mirror and duvet tests passed");
                        EditorApplication.update -= ExerciseMirror;
                        EditorApplication.Exit(0);
                        break;
                }
                mirrorFrame = Time.frameCount + frames;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= ExerciseMirror;
                EditorApplication.Exit(1);
            }
        }
    }
}
