using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    public static partial class AssemblySetup
    {
        const string BallTest = "Langley.TrackballPlay";
        static float ballNext, peak, peakCollider;
        static int phase, samples, lastFrame;
        static Vector3 restOffset, homeCenter;
        static double ballTimeout;

        public static void TestBall()
        {
            if (!Application.isBatchMode) throw new Exception("Batch only");
            EditorSceneManager.OpenScene(Scene);
            SessionState.SetBool(BallTest,true);
            EditorApplication.isPlaying=true;
        }

        [InitializeOnLoadMethod]
        static void StartBallTest()
        {
            if (!SessionState.GetBool(BallTest,false)) return;
            SessionState.EraseBool(BallTest);
            ballNext=Time.time+3;
            ballTimeout=EditorApplication.timeSinceStartup+120;
            EditorApplication.update+=CheckBall;
        }

        static void CheckBall()
        {
            try
            {
                if (EditorApplication.timeSinceStartup>ballTimeout) throw new TimeoutException("Ball step "+phase);
                if (!EditorApplication.isPlaying || Networking.LocalPlayer==null || Time.time<3) return;
                if (Time.frameCount==lastFrame) return;
                lastFrame=Time.frameCount;
                var desk=GameObject.Find("Desk Interaction").GetComponent<UdonBehaviour>();
                var rig=(Transform[])desk.GetProgramVariable("rig");
                var parts=(Transform[])desk.GetProgramVariable("parts");
                var body=rig[7].GetComponent<Rigidbody>();
                var grip=rig[7].GetComponent<UdonBehaviour>();
                var ballCenter=parts[7].GetComponent<Renderer>().bounds.center;
                var baseCenter=parts[4].GetComponent<Renderer>().bounds.center;
                void Click(int id)=>desk.GetComponentsInChildren<UdonBehaviour>().Single(b=>
                    b.GetComponent<BoxCollider>() && !b.GetComponent<Rigidbody>() && !b.GetComponent<Canvas>()
                    && b.GetProgramVariable("action") is int n && n==id).Interact();
                if (phase!=0 && phase!=4)
                {
                    peak=Mathf.Max(peak,(ballCenter-baseCenter-restOffset).magnitude);
                    peakCollider=Mathf.Max(peakCollider,Vector3.Distance(body.position,ballCenter));
                    samples++;
                }
                if (Time.time<ballNext) return;
                Debug.Log($"BALL step {phase} center={ballCenter:F5} base={baseCenter:F5} peak={peak:F6} physics={peakCollider:F6} samples={samples}");
                ballNext=Time.time+1.4f;
                switch(phase++)
                {
                    case 0:
                        homeCenter=ballCenter;
                        restOffset=ballCenter-baseCenter;
                        Click(5);break;
                    case 1:
                        Shot("../trackball/deployed",new Vector3(.715f,1.04f,.775f),baseCenter,38);
                        if (baseCenter.z<.45f) throw new Exception("Base did not deploy");
                        Click(5);break;
                    case 2:
                        if (Vector3.Distance(ballCenter,homeCenter)>.001f) throw new Exception("Ball not home");
                        Click(5);break;
                    case 3:
                        grip.OnPickup();
                        body.position+=Vector3.up*.20f;
                        grip.OnDrop();
                        body.velocity=Vector3.forward*1.8f;
                        ballNext=Time.time+.15f;break;
                    case 4:
                        if (body.isKinematic || Vector3.Distance(ballCenter,baseCenter)<.10f) throw new Exception("Ball not released");
                        Click(4);ballNext=Time.time+2.6f;break;
                    case 5:
                        if (!body.isKinematic || Vector3.Distance(ballCenter,homeCenter)>.001f || peak>.001f || peakCollider>.001f)
                            throw new Exception($"Ball alignment failed {peak:F6}, physics {peakCollider:F6}");
                        Debug.Log("BALL PLAY PASSED");
                        EditorApplication.update-=CheckBall;
                        EditorApplication.Exit(0);break;
                }
            }
            catch(Exception e)
            {
                Debug.LogException(e);EditorApplication.update-=CheckBall;EditorApplication.Exit(1);
            }
        }
    }
}
