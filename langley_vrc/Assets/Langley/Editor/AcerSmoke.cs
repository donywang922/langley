using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDK3.ClientSim;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string AcerTestKey = "Langley.AcerTest";
        static double acerDeadline;
        static int acerStep, acerFrame;
        static Vector3 mouseHome;

        public static void TestAcer()
        {
            if (!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(AcerTestKey,true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        static void ResumeAcer()
        {
            if (!SessionState.GetBool(AcerTestKey,false)) return;
            SessionState.EraseBool(AcerTestKey);
            acerDeadline = EditorApplication.timeSinceStartup+150;
            EditorApplication.update += ExerciseAcer;
        }

        static void ExerciseAcer()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > acerDeadline) throw new TimeoutException("Acer "+acerStep);
                if (!EditorApplication.isPlaying || Time.time<3 || Time.frameCount<acerFrame || Networking.LocalPlayer==null) return;
                var screen = GameObject.Find(AcerRoot).GetComponent<UdonBehaviour>();
                var terminal = (GameObject)screen.GetProgramVariable("terminal");
                var desk = GameObject.Find("Desk Interaction").GetComponent<UdonBehaviour>();
                var main = (Renderer)desk.GetProgramVariable("display");
                var mouse = ((Transform[])desk.GetProgramVariable("rig"))[1];
                var grip = mouse.GetComponent<UdonBehaviour>();
                var light = GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
                var sensor = mouse.Find("Optical sensor");
                string Row(string key,int index) => terminal.transform.Find(key+" "+index).GetComponent<Text>().text;
                string Name(int index) => Row("Player",index);
                string Detail(int index) => Row("Visit",index);
                void Check(bool ok,string label)
                {
                    if (!ok) throw new Exception($"Acer step {acerStep-1} failed: {label}");
                }
                void Shot(string key,Vector3 eye,Vector3 target,float fov)
                {
                    var cam = new GameObject("Acer check").AddComponent<Camera>();
                    cam.enabled = false;
                    cam.cullingMask &= ~LayerMask.GetMask("InternalUI","UiMenu","UI");
                    CaptureView(cam,eye,target,fov,"acer/"+key+".jpg");
                    UnityEngine.Object.Destroy(cam.gameObject);
                }
                var panel = screen.transform.position;
                void Closeup(string key) => Shot(key,panel-screen.transform.forward*.62f,panel,39);
                void DeskShot(string key) => Shot(key,new Vector3(.844f,1.29f,1.22f),new Vector3(.86f,1.008f,.235f),53);
                void MouseShot(string key,float distance,float tilt)
                {
                    Vector3 view = -sensor.forward*Mathf.Cos(tilt)+sensor.up*Mathf.Sin(tilt);
                    Shot(key,mouse.position+view*distance,mouse.position,47);
                }
                const string remote = "冬青 Haru";
                Debug.Log($"Acer step {acerStep}: {Detail(0)} {Name(0)} / {Detail(1)} {Name(1)}");
                switch (acerStep++)
                {
                    case 0:
                        Check(!terminal.activeSelf && !main.enabled,"initial power");
                        foreach (var eye in new[]{new Vector3(.84f,1.24f,1.09f),new Vector3(.75f,1.6f,1.21f)})
                        {
                            Check(Physics.Raycast(eye,panel-eye,out var hit,screen.proximity,~(1<<10),QueryTriggerInteraction.Collide)
                                && hit.collider.gameObject==screen.gameObject,"blocked by "+hit.collider);
                        }
                        ClientSimMain.SpawnRemotePlayer(remote);
                        break;
                    case 1:
                        screen.Interact();
                        Check(terminal.activeSelf && !main.enabled && screen.interactText=="关闭副屏","independent power");
                        Check(Name(0)==Networking.LocalPlayer.displayName && Detail(0).EndsWith("You"),"local join "+Name(0));
                        Check(Name(1)==remote && Detail(1).EndsWith("Online"),"join while off "+Name(1));
                        ClientSimMain.SpawnRemotePlayer("Nori_26");
                        break;
                    case 2:
                        Check(Name(2)=="Nori_26","live join");
                        ClientSimMain.RemovePlayer(VRCPlayerApi.AllPlayers.Single(p=>p.displayName==remote));
                        break;
                    case 3:
                        Check(Detail(1).EndsWith("Left"),"leave");
                        ClientSimMain.SpawnRemotePlayer(remote);
                        break;
                    case 4:
                        Check(Name(3)==remote && Detail(3).EndsWith("Online") && Detail(1).EndsWith("Left"),"new visit");
                        Closeup("history");
                        DeskShot("side");
                        screen.Interact();
                        Check(!terminal.activeSelf && screen.interactText=="查看加入历史","turn off");
                        ClientSimMain.SpawnRemotePlayer("<b>Test</b>\nX");
                        screen.Interact();
                        break;
                    case 5:
                        Check(Name(4)=="<b>Test</b> X" && !terminal.transform.Find("Player 4").GetComponent<Text>().supportRichText,"plain text");
                        mouseHome = mouse.position;
                        grip.OnPickup();
                        mouse.position += Vector3.up*.19f;
                        mouse.rotation = Quaternion.Euler(0,0,180);
                        Check(main.enabled && terminal.activeSelf,"both monitors");
                        Check(sensor.GetComponent<Renderer>().sharedMaterial.shader.name=="Langley/DeathAdder"
                            && !sensor.GetComponent<Collider>(),"sensor setup");
                        MouseShot("direct",.197f,.055f);
                        MouseShot("angle",.197f,.33f);
                        MouseShot("detail",.074f,.32f);
                        light.Interact();
                        break;
                    case 6:
                        MouseShot("night",.197f,.055f);
                        MouseShot("night-angle",.197f,.32f);
                        light.Interact();
                        grip.OnDrop();
                        Check(Vector3.Distance(mouse.position,mouseHome)<.001f && Quaternion.Angle(mouse.rotation,Quaternion.identity)<.1f,"mouse home");
                        for (int i=0;i<JoinHistory.Capacity+1;i++) ClientSimMain.SpawnRemotePlayer(i==6 ? new string('宽',32) : "Player_"+i);
                        break;
                    case 7:
                        Check(Name(0)=="Player_1" && Name(JoinHistory.Capacity-1)=="Player_"+JoinHistory.Capacity,"history wrap");
                        var longest = terminal.transform.Find("Player 5").GetComponent<Text>();
                        Check(longest.cachedTextGenerator.lineCount==1 && longest.cachedTextGenerator.characterCountVisible>=32,"long name");
                        Closeup("full");
                        DeskShot("both");
                        screen.Interact();
                        Check(main.enabled && !terminal.activeSelf,"main unaffected");
                        Debug.Log("Acer and mouse checks passed");
                        EditorApplication.update -= ExerciseAcer;
                        EditorApplication.Exit(0);
                        break;
                }
                acerFrame = Time.frameCount+5;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= ExerciseAcer;
                EditorApplication.Exit(1);
            }
        }
    }
}
