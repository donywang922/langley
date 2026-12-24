using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDK3.Components;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string TestKey = "Langley.MarkerSmoke";
        static int step;
        static int sample;
        static float pressedAt;
        static int frame;
        static double start;
        static Camera testView;

        // Invoke with -batchmode -executeMethod Langley.Editor.RoomWorkflow.TestMarkers
        // without -quit. No test data is saved to the scene.
        public static void TestMarkers()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Batch mode only");
            var scene = OpenOrCreateRoom();
            var geometry = scene.GetRootGameObjects().Single(g => g.name == "Room Geometry");
            var integrated = GameObject.Find("Room Assembly");
            if (!integrated)
            {
                var bin = FindMesh(geometry.transform,"P_ThreadBin").gameObject;
                if (!bin.isStatic || bin.GetComponent<VRCPickup>() || bin.GetComponent<Rigidbody>())
                    throw new InvalidOperationException("Thread bin must be static");
            }
            if (Station(scene).transform.childCount != Hues.Length)
                throw new InvalidOperationException("Missing markers");
            if (!integrated) VerifyDeskPreview();
            SessionState.SetBool(TestKey,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumeMarkerTest()
        {
            if (!Application.isBatchMode || !SessionState.GetBool(TestKey,false)) return;
            SessionState.EraseBool(TestKey);
            start = EditorApplication.timeSinceStartup;
            EditorApplication.update += RunMarkerTest;
        }

        static void RunMarkerTest()
        {
            try
            {
                if (EditorApplication.timeSinceStartup-start > 90)
                    throw new TimeoutException("ClientSim step " + step);
                if (!EditorApplication.isPlaying || Time.time < 3 || Networking.LocalPlayer == null || frame == Time.frameCount)
                    return;
                frame = Time.frameCount;
                var station = GameObject.Find(StationName).transform;
                int index = sample;
                var root = station.GetChild(index);
                var grip = root.Find("Pen");
                var pen = grip.GetComponent<UdonBehaviour>();
                var cap = grip.Find("P_PenCap"+index);
                var ui = root.Find("Bureau/UI").gameObject;
                var trail = root.GetComponentInChildren<TrailRenderer>(true);
                if (step == 0)
                {
                    if (!testView) testView = new GameObject("Test camera").AddComponent<Camera>();
                    testView.enabled = false;
                    if (sample == 0)
                    {
                        foreach (Transform m in station) m.Find("Bureau/UI").gameObject.SetActive(true);
                        CaptureView(testView,new Vector3(.236f,1.047f,1.44f),new Vector3(.054f,.919f,1.44f),31,"markers-lid.jpg");
                        foreach (Transform m in station) m.Find("Bureau/UI").gameObject.SetActive(false);
                    }
                    foreach (Transform item in station)
                    {
                        var p = item.Find("Pen");
                        if (item.Find("Bureau/UI").gameObject.activeSelf || !p.GetComponent<VRCPickup>() ||
                            !p.GetComponent<VRCObjectSync>() || p.GetComponent<CapsuleCollider>().radius > .013f)
                            throw new InvalidOperationException("Invalid stored pickup " + item.name);
                    }
                    if (sample == 0) CaptureView(testView,new Vector3(.54f,1.47f,1.62f),new Vector3(.089f,.87f,1.44f),29,"markers-player.jpg");
                    if (sample == 0) CaptureView(testView,new Vector3(.178f,1.181f,1.456f),new Vector3(.088f,.88f,1.44f),28,"markers-box.jpg");
                    pen.OnPickup();
                }
                if (step == 4)
                {
                    if (cap.localPosition.z > -.036f || ui.activeSelf)
                        throw new InvalidOperationException("Failed cap post or box menu gate");
                    grip.SetPositionAndRotation(new Vector3(.34f,1.03f,1.54f),Quaternion.Euler(15,0,0));
                }
                if (step == 9)
                {
                    if (!ui.activeSelf) throw new InvalidOperationException("Hidden outside box");
                    pen.OnPickupUseDown();
                }
                if (step >= 12 && step < 52)
                {
                    if (!trail.gameObject.activeSelf) throw new InvalidOperationException("No live trail");
                    float t = (step-12)/39f;
                    grip.position = new Vector3(.34f,1.03f+.028f*Mathf.Sin(t*2*Mathf.PI),1.54f+.17f*t);
                }
                if (step == 55) pen.OnPickupUseUp();
                if (step == 70)
                {
                    var ink = GameObject.Find("QvPen_Objects").GetComponentsInChildren<LineRenderer>()
                        .FirstOrDefault(line => line.positionCount > 3);
                    if (!ink) throw new InvalidOperationException("No completed ink");
                    if (Vector4.Distance(ink.colorGradient.Evaluate(0),Inks[index]) > .015f)
                        throw new InvalidOperationException("Wrong stroke color");
                    // QvPen reverses trail positions before packing completed strokes.
                    if (Vector3.Distance(grip.Find("InkPosition").position,ink.GetPosition(0)) > .012f)
                        throw new InvalidOperationException("Detached stroke tip");
                    Debug.Log($"Marker ink: {ink.positionCount} points, {ink.colorGradient.Evaluate(0)}");
                    if (sample == 0) CaptureView(testView,new Vector3(.73f,1.142f,1.596f),new Vector3(.34f,1.023f,1.66f),29,"markers-write.jpg");
                    pen.OnDrop();
                }
                if (step == 77)
                {
                    if (cap.localPosition != Vector3.zero || !ui.activeSelf || !ui.transform.Find("Clear").gameObject.activeSelf)
                        throw new InvalidOperationException("Drop did not recap or enable controls");
                    if (sample == 0) CaptureView(testView,new Vector3(.251f,1.052f,1.442f),new Vector3(.053f,.918f,1.44f),28,"markers-menu.jpg");
                    ui.transform.Find("Clear").GetComponent<UdonBehaviour>().Interact();
                    pressedAt = Time.time;
                }
                if (step == 78)
                {
                    if (Time.time-pressedAt < .65f) return;
                    if (GameObject.Find("QvPen_Objects").GetComponentsInChildren<LineRenderer>().Any(l => l.positionCount > 3))
                        throw new InvalidOperationException("The lid eraser failed to clear the stroke");
                    ui.transform.Find("Respawn").GetComponent<UdonBehaviour>().Interact();
                }
                if (step == 95)
                {
                    if (ui.activeSelf || Vector3.Distance(grip.position,root.position) > .003f)
                        throw new InvalidOperationException("Respawn did not hide menu");
                    if (Quaternion.Angle(grip.localRotation,Quaternion.LookRotation(Rest[index].tip,Rest[index].up)) > .1f)
                        throw new InvalidOperationException("Incorrect marker rotation on respawn");
                }
                if (step == 109)
                {
                    if (GameObject.Find("QvPen_Objects").GetComponentsInChildren<LineRenderer>().Any(l => l.positionCount > 3))
                        throw new InvalidOperationException("Ink was not cleared");
                    if (++sample < Hues.Length)
                    {
                        step = 0;
                        return;
                    }
                    Debug.Log("Verified nine colors, lid erase, respawn orientation");
                    Debug.Log("Verified ClientSim QvPen pickup, stroke, cap, menu, respawn and static thread bin");
                    EditorApplication.update -= RunMarkerTest;
                    EditorApplication.Exit(0);
                }
                step++;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= RunMarkerTest;
                EditorApplication.Exit(1);
            }
        }
    }
}
