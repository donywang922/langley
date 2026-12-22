using System;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string X3Test = "Langley.TestYoYo";
        static int x3Tick, x3Frame;
        static double x3Timeout;
        static readonly Vector3 Hand = new Vector3(1.44f,1.55f,2.25f);
        static Vector3 holding, indexTip;
        enum Trial { Right, Left, Reverse, Short, Slow, Slip, Empty, Tug, Guide, Miss }
        static Trial trial;

        public static void TestYoYo()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(X3Test,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumeYoYo()
        {
            if (!SessionState.GetBool(X3Test,false)) return;
            SessionState.EraseBool(X3Test);
            x3Timeout = EditorApplication.timeSinceStartup+120;
            EditorApplication.update += ExerciseYoYo;
        }

        static VRCPlayerApi.TrackingData X3Pose(VRCPlayerApi p,VRCPlayerApi.TrackingDataType kind)
        {
            bool main = trial == Trial.Left ? kind==VRCPlayerApi.TrackingDataType.LeftHand : kind==VRCPlayerApi.TrackingDataType.RightHand;
            Vector3 point = kind==VRCPlayerApi.TrackingDataType.Head ? Hand :
                main ? holding-Vector3.forward*.045f : indexTip-Vector3.forward*.085f;
            return new VRCPlayerApi.TrackingData(point, Quaternion.identity);
        }

        // Drive the compiled behaviour with tracked poses at the physics rate.
        static void ExerciseYoYo()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > x3Timeout) throw new TimeoutException("X3 tick "+x3Tick);
                if (!EditorApplication.isPlaying || Time.time<3 || Time.frameCount==x3Frame || Networking.LocalPlayer==null) return;
                x3Frame = Time.frameCount;
                var g = GameObject.Find(YoYoRoot);
                var u = g.GetComponent<UdonBehaviour>();
                var spool = g.GetComponentInChildren<MeshRenderer>();
                var rope = g.GetComponentInChildren<LineRenderer>();
                void Check(bool ok,string what)
                {
                    if (!ok) throw new Exception($"X3 {trial} tick {x3Tick}: {what} at {spool.transform.position:F4}, line {rope.enabled}");
                }
                void Trigger(bool down) => u.RunInputEvent("_inputUse",new UdonInputEventArgs(down,trial == Trial.Left ? HandType.RIGHT : HandType.LEFT));
                bool shouldCatch = trial == Trial.Right || trial == Trial.Left || trial == Trial.Guide;
                float offset = trial == Trial.Guide ? .012f : 0;
                Vector3 contact = Hand-Vector3.up*.5f+Vector3.forward*offset;
                float side = trial == Trial.Left || trial == Trial.Reverse ? 1 : -1;
                if (x3Tick == 0 && trial == Trial.Right)
                {
                    Time.captureFramerate = 120;
                    VRCPlayerApi._GetTrackingData += X3Pose;
                    VRCPlayerApi._IsUserInVR += p => true;
                    VRC_Pickup._GetPickupHand += pickup => trial == Trial.Left ? VRC_Pickup.PickupHand.Left : VRC_Pickup.PickupHand.Right;
                }
                if (x3Tick == 0)
                {
                    holding = Hand+Vector3.up*(3.5f/120);
                    indexTip = contact+Vector3.right*(side*.04f);
                    u.OnPickup();
                }
                if (x3Tick == 45) holding = Hand;
                if (x3Tick == 135) Trigger(true);
                if (x3Tick == 140 && trial != Trial.Empty && trial != Trial.Tug) Trigger(false);
                if (x3Tick == 142)
                {
                    Check(rope.enabled && Vector3.Distance(spool.transform.position,Hand+Vector3.down*.9f)<.002f,"sleeper");
                    if (trial != Trial.Tug) indexTip = contact;
                }
                if (trial == Trial.Tug && x3Tick>142 && x3Tick<=204)
                {
                    holding = Hand+Vector3.up*(.12f*Mathf.Sin((x3Tick-142)*.1f));
                    indexTip = contact-Vector3.right*.4f;
                }
                else if (x3Tick > 142 && x3Tick <= 204)
                {
                    float t = Mathf.Clamp01((x3Tick-142)/19f);
                    indexTip = Vector3.Lerp(contact,Hand+new Vector3(side*.35f,-.65f,offset),t);
                    if (trial == Trial.Miss) holding = Hand+Vector3.forward*(.16f*t);
                }
                if (x3Tick == 205 && trial != Trial.Tug)
                {
                    if (trial == Trial.Miss)
                        Check((bool)u.GetProgramVariable("hooked") && !(bool)u.GetProgramVariable("mounted"),"outside cup");
                    else Check(rope.enabled && Vector3.Distance(rope.GetPosition(4),spool.transform.position)<.001f &&
                        Vector3.Distance(rope.GetPosition(8),indexTip)<.001f,"sliding mount");
                    if (trial == Trial.Slow || trial == Trial.Slip) u.SetProgramVariable("spin",trial == Trial.Slow ? 80f : 154f);
                    if (trial != Trial.Empty) Trigger(true);
                }
                if (trial != Trial.Tug && x3Tick >= 205 && x3Tick < (trial == Trial.Short ? 211 : 221))
                    indexTip = Vector3.MoveTowards(indexTip,spool.transform.position,.005f);
                if (x3Tick == 221) Trigger(false);
                if (x3Tick == 225)
                    Check((int)u.GetProgramVariable("phase")==((shouldCatch || trial == Trial.Slip) ? 3 : 2),"bind decision");
                if (x3Tick == 315)
                {
                    if (shouldCatch) Check(!rope.enabled && Vector3.Distance(spool.transform.position,Hand)<.001f,"catch");
                    else Check(rope.enabled && (int)u.GetProgramVariable("phase")!=3,"unexpected return");
                    u.OnDrop();
                    Check(g.transform.position == (Vector3)u.GetProgramVariable("home"),"drop reset");
                    Debug.Log("X3 ClientSim verified "+trial);
                    if (++trial <= Trial.Miss) { x3Tick=0; return; }
                    EditorApplication.update -= ExerciseYoYo;
                    EditorApplication.Exit(0);
                }
                x3Tick++;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= ExerciseYoYo;
                EditorApplication.Exit(1);
            }
        }
    }
}
