using System;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Editor {
 public static partial class AssemblySetup {
    const string TestKey="Langley.AssemblyPlay";
    static int step;
    static float next;
    static double limit;
    public static void RetestPhysics(){ConfigurePhysics();Play();}
    public static void Play(){
        if(!Application.isBatchMode)throw new Exception("Batch only");
        EditorSceneManager.OpenScene(Scene);
        SessionState.SetBool(TestKey,true);EditorApplication.isPlaying=true;
    }
    [InitializeOnLoadMethod]
    static void Resume(){
        if(!SessionState.GetBool(TestKey,false))return;
        SessionState.EraseBool(TestKey);limit=EditorApplication.timeSinceStartup+155;next=3;
        EditorApplication.update+=Exercise;
    }
    static void Exercise(){
        try{
            if(EditorApplication.timeSinceStartup>limit)throw new TimeoutException("Play "+step);
            if(!EditorApplication.isPlaying||Time.time<next||Networking.LocalPlayer==null)return;
            next=Time.time+.38f;
            var room=GameObject.Find(Group).transform;
            Transform T(string k)=>room.Find(k);
            UdonBehaviour B(string k)=>T(k).GetComponent<UdonBehaviour>();
            void Check(bool ok,string message){if(!ok)throw new Exception("Assembly "+step+" "+message);}
            bool Seated(string k)=>(bool)B(k).GetProgramVariable("docked");
            void Return(string k){
                var p=(Transform)B(k).GetProgramVariable("socket");
                T(k).position=p.position;B(k).OnDrop();
            }
            var light=GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
            void CheckLight(bool night){
                var targets=((Array)light.GetProgramVariable("listeners")).Cast<UdonBehaviour>().ToArray();
                Check(targets.Length==7,"listeners");
                foreach(var b in targets){
                    if(b.TryGetProgramVariable("blades",out var blades) && blades is Renderer slats)
                        Check(slats.sharedMaterial==(Material)b.GetProgramVariable(night?"night":"day"),"blinds material");
                    else if(b.TryGetProgramVariable("cloth",out var cloth) && cloth is Material cover)
                        Check((cover.GetFloat("_Dusk")>.5f)==night,"duvet night");
                    else {
                        if(!b.TryGetProgramVariable("dark",out var state))state=b.GetProgramVariable("night");
                        Check((bool)state==night,"lighting "+b.name);
                    }
                }
            }
            var desk=GameObject.Find("Desk Interaction").GetComponent<UdonBehaviour>();
            var rig=(Transform[])desk.GetProgramVariable("rig");
            void Click(int id){
                desk.GetComponentsInChildren<UdonBehaviour>().Single(b=>b.GetComponent<BoxCollider>() && !b.GetComponent<Rigidbody>() && !b.GetComponent<Canvas>() && b.GetProgramVariable("action") is int n && n==id).Interact();
            }
            Debug.Log("ASSEMBLY PLAY "+step);
            switch(step++){
                case 0:
                    var idle=room.GetComponentsInChildren<UdonBehaviour>().Where(b=>b.TryGetProgramVariable("queued",out var pending) && pending is bool).ToArray();
                    Debug.Log("IDLE TICKS "+idle.Count(b=>(bool)b.GetProgramVariable("queued"))+" / "+idle.Length);
                    Check(idle.Length==45 && !idle.Any(b=>(bool)b.GetProgramVariable("queued") && b.name!="Dragon"),"idle callback");
                    var bed=GameObject.Find("BedFrame");
                    Check(bed.layer==0 && GameObject.Find("Mattress").layer==0,"bed default");
                    Check(Physics.GetIgnoreLayerCollision(17,10)&&Physics.GetIgnoreLayerCollision(17,9)&&!Physics.GetIgnoreLayerCollision(17,13),"walkthrough matrix");
                    foreach(var k in new[]{"SewingDesk","MonitorRiser","DrawerCabinet","ComputerDesk"})
                        Check(UnityEngine.Object.FindObjectsOfType<MeshCollider>().Any(c=>c.name==k&&c.gameObject.layer==17),"walkthrough "+k);
                    B("Bed collision").Interact();
                    Check(bed.layer==17&&GameObject.Find("Mattress").layer==17,"bed off");
                    Shot("../physics/pass",new Vector3(2.63f,1.04f,.48f),new Vector3(2.68f,.88f,.10f),32);
                    B("Bed collision").Interact();
                    Check(bed.layer==0&&GameObject.Find("Mattress").layer==0,"bed on");
                    Check(Seated("Tray")&&Seated("Driver"),"initial");
                    B("Sleeve").OnPickup();T("Sleeve").position+=Vector3.right*.06f;B("Sleeve").OnPickupUseDown();break;
                case 1:
                    Check(!Seated("Tray")&&Seated("Driver")&&T("Tray").position.y>T("Sleeve").position.y+.08f,"tray eject");
                    Check(Vector3.Distance(T("Driver").position,((Transform)B("Driver").GetProgramVariable("socket")).position)<.002f,"nested driver follow");
                    B("Tray").OnPickup();B("Tray").OnPickupUseDown();break;
                case 2:
                    Check(!Seated("Driver"),"driver eject");
                    B("Driver").OnPickup();Return("Tray");Return("Driver");
                    Check(Seated("Tray")&&Seated("Driver"),"tray first");
                    B("Sleeve").OnPickupUseDown();B("Tray").OnPickup();B("Tray").OnPickupUseDown();break;
                case 3:
                    B("Driver").OnPickup();Return("Driver");Return("Tray");
                    Check(Seated("Tray")&&Seated("Driver"),"driver first");
                    B("Sleeve").OnDrop();
                    B("Case").OnPickup();B("Case").OnPickupUseDown();break;
                case 4:
                    Check(T("Caliper").gameObject.activeInHierarchy,"caliper visible");
                    B("Caliper").OnPickup();B("Caliper").OnPickupUseDown();break;
                case 5:
                    Check(T("Caliper/Part10").localPosition.x>.14f,"jaw");
                    B("Caliper").OnDrop();B("Case").OnPickupUseDown();
                    Check(!T("Caliper").gameObject.activeSelf,"case closed");
                    B("Notebook").Interact();B("Dell accessories").Interact();next+=.7f;break;
                case 6:
                    Check(Quaternion.Angle(T("Notebook/Lid").localRotation,Quaternion.Euler(108,0,0))<1 && T("Gemini/Gemini RGB").GetComponent<Camera>().enabled,"camera");
                    Check(T("Unfold").gameObject.activeSelf&&!T("Portable").gameObject.activeSelf,"debian");
                    B("Notebook").Interact();B("Dell accessories").Interact();
                    B("TI84").OnPickup();B("TI84").OnPickupUseDown();B("Brother/Machine power").Interact();
                    light.Interact();break;
                case 7:
                    CheckLight(true);
                    Check(GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>().intensity==0,"night switch");
                    Check(GameObject.Find("EntryStar").GetComponent<Renderer>().sharedMaterial.shader.name=="Langley/NightRoom","night rug");
                    Check(T("TI84/Part10").localPosition.z<-.1f && T("TI84/Part1").GetComponent<Renderer>().sharedMaterial.GetFloat("_On")>.5f,"calculator");
                    Check(T("Brother/Part21").GetComponent<Renderer>().sharedMaterial.GetFloat("_On")>.5f,"sewing");
                    Shot("../physics/night-play",new Vector3(2.72f,1.62f,3.32f),new Vector3(.8f,.92f,1.15f),63);
                    Shot("night",new Vector3(.91f,1.47f,1.38f),new Vector3(.75f,.974f,.27f),49);
                    light.Interact();B("TI84").OnDrop();
                    Shot("../physics/day-play",new Vector3(2.72f,1.62f,3.32f),new Vector3(.8f,.92f,1.15f),63);
                    B("Round").OnPickup();T("Round").position=new Vector3(1,1.2f,1);
                    B("Odd").OnPickup();B("SquareMag").OnPickup();break;
                case 8:
                    CheckLight(false);
                    Check(GameObject.Find("Room Reflection").GetComponent<ReflectionProbe>().intensity>0,"day switch");
                    Check(GameObject.Find("EntryStar").GetComponent<Renderer>().sharedMaterial.shader.name=="Langley/ShadowReceiver","day rug");
                    T("Odd").position=T("Round").position+T("Round").up*.014f;
                    T("SquareMag").position=T("Round").position-T("Round").up*.014f;
                    B("Odd").OnDrop();B("SquareMag").OnDrop();break;
                case 9:
                    Check(B("Odd").GetProgramVariable("attached")!=null && B("SquareMag").GetProgramVariable("attached")!=null,"magnet stack");
                    Check(Vector3.Distance(T("Odd").position,T("SquareMag").position)>.008f,"magnet overlap");
                    B("Gamepad").OnPickup();T("Gamepad").position+=Vector3.up*.25f;break;
                case 10:
                    Check(T("Cable_手柄/Part0").GetComponent<Renderer>().sharedMaterial.GetVector("_Delta").y>.23f,"cable");
                    B("Gamepad").OnDrop();
                    B("Brother/Machine power").Interact();
                    Check(!T("Gemini/Gemini RGB").GetComponent<Camera>().enabled,"camera off");
                    B("Meter").OnPickup();B("Meter").OnPickupUseDown();
                    Click(6);next+=1.4f;break;
                case 11:
                    Check(!(bool)B("Brother/Machine power").GetProgramVariable("queued"),"motor off");
                    Check(T("Cable_手柄/Part0").GetComponent<Renderer>().sharedMaterial.GetVector("_Delta").magnitude<.001f,"cable return");
                    Check(T("Meter/Part10").localPosition.magnitude>.05f,"probe physics");
                    B("Meter").OnDrop();
                    Check(rig[5].position.z>.48f && rig[1].position.x>.86f,"MIDI clearance");
                    Shot("midi",new Vector3(.86f,1.46f,1.18f),new Vector3(.8f,.72f,.39f),46);
                    Click(4);next+=2.4f;break;
                case 12:
                    Check(rig[3].position.z>.45f&&rig[5].position.z<.2f,"tablet");
                    Click(5);next+=2.4f;break;
                case 13:
                    Check(rig[4].position.z>.45f && rig[3].position.z<.25f,"trackball");
                    Click(5);next+=1.1f;break;
                case 14:
                    Check(Vector3.Distance(rig[1].position,new Vector3(.735f,.733f,.523f))<.002f,"mouse home");
                    foreach(string k in new[]{"Tracker","Swatch","Crimper","Stripper","Scissors","Tweezers","Melon","Dragon","Pins"}){
                        B(k).OnPickup();B(k).OnPickupUseDown();
                    }
                    B("Cushion").OnPickup();B("Cushion").OnDrop();
                    Check(!T("Cushion").GetComponent<Rigidbody>().isKinematic,"throw");
                    next=Time.time+.21f;break;
                case 15:
                    foreach(string k in new[]{"Swatch","Crimper","Stripper","Scissors","Tweezers","Melon"}){
                        Check(Quaternion.Angle(T(k+"/Part10").localRotation,Quaternion.identity)>.2f,k+" motion");
                        B(k).OnPickupUseUp();
                    }
                    Check(T("Dragon/Part10").localPosition.y<-.002f,"clicker");
                    B("Dragon").OnDrop();B("Tracker").OnDrop();break;
                case 16:
                    Check(T("Tracker/Part10").GetComponent<Renderer>().sharedMaterial.GetFloat("_On")==0,"tracker release");
                    Check(Quaternion.Angle(T("Crimper/Part10").localRotation,Quaternion.identity)>1,"ratchet lock");
                    Check(T("Dragon/Part10").localPosition.sqrMagnitude<.000001f,"clicker release");
                    B("Crimper").OnPickupUseDown();next+=.55f;break;
                case 17:
                    B("Crimper").OnPickupUseUp();next+=2.7f;break;
                case 18:
                    Check(!T("Pins/Part10").gameObject.activeSelf,"missing pin");
                    Check(Quaternion.Angle(T("Crimper/Part10").localRotation,Quaternion.identity)<.1f,"ratchet release");
                    B("SquareMag").OnPickup();
                    T("SquareMag").SetPositionAndRotation(new Vector3(1.5f,.28f,2.8f),Quaternion.identity);
                    B("Shell").OnPickup();
                    T("Shell").SetPositionAndRotation(new Vector3(1.04f,.32f,2.47f),Quaternion.identity);
                    next=Time.time+.55f;break;
                case 19:
                    T("SquareMag").position+=Vector3.right*.032f;
                    B("SquareMag").OnDrop();
                    var rb=T("SquareMag").GetComponent<Rigidbody>();
                    Debug.Log("THROW velocity "+rb.velocity.ToString("F4"));
                    Check(!rb.isKinematic && rb.velocity.x>.05f,"released velocity");
                    B("Shell").OnDrop();
                    next=Time.time+2.7f;break;
                case 20:
                    foreach(string k in new[]{"SquareMag","Shell"}){
                        var rigid=T(k).GetComponent<Rigidbody>();
                        var col=T(k).GetComponent<Collider>();
                        var mf=T(k+"/Part0").GetComponent<MeshFilter>();
                        float low=mf.sharedMesh.vertices.Min(v=>mf.transform.TransformPoint(v).y);
                        Debug.Log($"REST {k} y={low:F6} collider={col.bounds.min.y:F6} speed={rigid.velocity.magnitude:F5} position={T(k).position:F4}");
                        Check(low>-.003f&&low<.003f&&rigid.velocity.magnitude<.035f,"settled "+k);
                    }
                    B("Bed collision").Interact();
                    var test=T("SquareMag").GetComponent<Rigidbody>();
                    test.position=new Vector3(2.12f,.73f,1.55f);
                    test.rotation=Quaternion.identity;
                    test.velocity=Vector3.zero;
                    test.WakeUp();
                    next=Time.time+1.7f;break;
                case 21:
                    Debug.Log("BED SUPPORT "+T("SquareMag").position.ToString("F5"));
                    Check(T("SquareMag").position.y>.48f && T("SquareMag").position.y<.53f,"bed holds item in pass mode");
                    B("Bed collision").Interact();
                    var behaviours=UnityEngine.Object.FindObjectsOfType<UdonBehaviour>();
                    var missing=behaviours.Where(b=>b.enabled&&!b.IsInitialized).Select(b=>b.name).ToArray();
                    Debug.Log("UDON ACTIVE "+behaviours.Length+" UNINITIALIZED "+missing.Length+" "+string.Join(",",missing));
                    Check(missing.Length==0,"Udon initialization");
                    Debug.Log("ASSEMBLY PLAY PASSED");EditorApplication.update-=Exercise;EditorApplication.Exit(0);break;
            }
        }catch(Exception e){Debug.LogException(e);EditorApplication.update-=Exercise;EditorApplication.Exit(1);}
    }
 }
}
