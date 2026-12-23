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
        const string DeskTestKey="Langley.CheckWorkstation";
        static Vector3 aim, ballStart, mouseStart, penStart;
        static Vector4 angleStart;
        static int tick, lastTick, blocked;
        static float nextTick;
        static double deadline;
        static Camera preview;
        static Renderer questShell;
        static Renderer[] movingDeskParts;
        static float questGap=float.PositiveInfinity;

        public static void TestDesk()
        {
            if(!Application.isBatchMode) throw new Exception("Batch mode only");
            var scene=OpenOrCreateRoom();
            var geometry=scene.GetRootGameObjects().Single(o=>o.name=="Room Geometry");
            var active=geometry.GetComponentsInChildren<MeshRenderer>().Where(r=>DeskSurface(r.name)).ToArray();
            var integrated=GameObject.Find("Room Assembly");
            if(active.Length!=(integrated?32:34) || active.Any(r=>r.lightProbeUsage!=UnityEngine.Rendering.LightProbeUsage.BlendProbes ||
                r.sharedMaterial.shader.name!=DeskShader || r.gameObject.isStatic))
                throw new Exception("Desk parts must use the moving surface shader and blended probes");
            if(geometry.GetComponentsInChildren<MeshRenderer>().Any(r=>r.name=="P_TouchL" || r.name=="P_TouchR" || r.name=="P_QuestStand"))
                throw new Exception("Retired Quest accessories still present");
            var headset=integrated?integrated.transform.Find("Quest/Part0").GetComponent<MeshRenderer>():FindMesh(geometry.transform,"P_Quest");
            var matBounds=integrated?integrated.transform.Find("Mat/Part0").GetComponent<Renderer>().bounds:FindMesh(geometry.transform,"Sakura").bounds;
            var deskTop=FindMesh(geometry.transform,"ComputerDesk").bounds;
            var mesh=headset.GetComponent<MeshFilter>().sharedMesh;
            var baseHeight=mesh.vertices.Min(p=>headset.transform.TransformPoint(p).y);
            if(Mathf.Abs(baseHeight-deskTop.max.y)>(integrated?.004f:.0003f) || headset.bounds.max.x>deskTop.max.x ||
               headset.bounds.max.z>deskTop.max.z || headset.bounds.Intersects(matBounds))
                throw new Exception("Headset must rest on the uncovered desk");
            Debug.Log($"Verified Quest base {baseHeight:F5} vs desk {deskTop.max.y:F5}, bounds {headset.bounds.min:F4} to {headset.bounds.max:F4}");
            var night=AssetDatabase.LoadAssetAtPath<Texture3D>(NightField);
            if(!night || !GameObject.Find("Desk Light Probes") ||
               active.Any(r=>AssetDatabase.LoadAssetAtPath<Material>($"{NightFolder}/{r.name}.mat").GetTexture("_Field")!=night))
                throw new Exception("Missing desk night volume");
            Debug.Log($"Verified {active.Length} moving renderers and both desk lighting states");
            var contacts=GameObject.Find("Desk Interaction").GetComponentsInChildren<MeshRenderer>()
                .Where(r=>r.name=="Desk contact").ToArray();
            if(contacts.Length!=(integrated?6:7) || contacts.Any(r=>!r.sharedMaterial.GetTexture("_MainTex")))
                throw new Exception("Missing desk contact visibility");
            var reflection=GameObject.Find("Desk Reflection").GetComponent<ReflectionProbe>();
            if(!reflection.bakedTexture || reflection.resolution!=128)
                throw new Exception("Missing local desk cubemap");
            SessionState.SetBool(DeskTestKey,true);
            EditorApplication.isPlaying=true;
        }

        [InitializeOnLoadMethod]
        static void ResumeDesk()
        {
            if (!SessionState.GetBool(DeskTestKey,false)) return;
            SessionState.EraseBool(DeskTestKey);
            deadline=EditorApplication.timeSinceStartup+100;
            EditorApplication.update+=ExerciseDesk;
        }

        static VRCPlayerApi.TrackingData Sight(VRCPlayerApi player,VRCPlayerApi.TrackingDataType kind)
        {
            var p=new Vector3(.75f,1.28f,1.07f);
            return new VRCPlayerApi.TrackingData(p,Quaternion.LookRotation(aim-p));
        }

        static void ExerciseDesk()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>deadline) throw new Exception("Timed out at "+tick);
                if(!EditorApplication.isPlaying || Time.time<Mathf.Max(3,nextTick) || Networking.LocalPlayer==null || lastTick==Time.frameCount) return;
                lastTick=Time.frameCount;
                var root=GameObject.Find("Desk Interaction");
                var desk=root.GetComponent<UdonBehaviour>();
                var rig=(Transform[])desk.GetProgramVariable("rig");
                if(!questShell)
                {
                    questShell=(GameObject.Find("Room Assembly/Quest/Part0")??GameObject.Find("P_Quest")).GetComponent<Renderer>();
                    movingDeskParts=((Transform[])desk.GetProgramVariable("parts")).Select(part=>part.GetComponentInChildren<Renderer>()).ToArray();
                }
                var headset=questShell.bounds;
                foreach(var part in movingDeskParts)
                {
                    var b=part.bounds;
                    float gap=Mathf.Max(headset.min.x-b.max.x,b.min.x-headset.max.x,headset.min.z-b.max.z,b.min.z-headset.max.z,headset.min.y-b.max.y,b.min.y-headset.max.y);
                    if(gap<.003f) throw new Exception($"{part.name} clearance to Quest is {gap:F4} m");
                    questGap=Mathf.Min(questGap,gap);
                }
                if(Time.time<nextTick) return;
                var screen=(Renderer)desk.GetProgramVariable("display");
                var keys=(Transform[])desk.GetProgramVariable("keys");
                var controls=root.GetComponentsInChildren<UdonBehaviour>().Where(b=>b.GetComponent<BoxCollider>() && !b.GetComponent<Rigidbody>() && !b.GetComponent<Canvas>());
                void Check(bool ok,string what) { if(!ok) throw new Exception("Desk step "+tick+" "+what); }
                UdonBehaviour Button(int id) => controls.Single(b=>(int)b.GetProgramVariable("action")==id);
                void Click(int id) => Button(id).Interact();
                void Reach(UdonBehaviour control,float z)
                {
                    Physics.SyncTransforms();
                    var b=control.GetComponent<Collider>().bounds;
                    var point=b.center+Vector3.forward*z;
                    var eye=new Vector3(.84f,1.28f,1.08f);
                    var hit=Physics.RaycastAll(eye,point-eye,1.8f).OrderBy(h=>h.distance)
                        .FirstOrDefault(h=>h.collider.GetComponent<UdonBehaviour>() || h.collider.GetComponent<MeshCollider>());
                    if (!hit.collider || hit.collider.gameObject!=control.gameObject)
                    {
                        blocked++;
                        Debug.LogWarning(control.name+" obscured by "+(hit.collider?hit.collider.name:"miss"));
                    }
                }
                void Screen(int n)
                {
                    Check(screen.enabled==(n!=0 && n!=2) && screen.sharedMaterial.GetFloat("_Mode")==n,"screen "+n);
                    var video=(Renderer)desk.GetProgramVariable("videoScreen");
                    var ui=(GameObject)desk.GetProgramVariable("videoUI");
                    var power=(BoxCollider)desk.GetProgramVariable("power");
                    Check(video.enabled==(n==2) && ui.activeSelf==(n==2),"video page");
                    Check((power.center.y<-.17f)==(n==2),"power target");
                    if(n==1) Check(screen.sharedMaterial.mainTexture.name=="DisplayDesktop","desktop screenshot");
                    Check((Shader.GetGlobalVector("_UdonLangleyScreen").z>.5f)==(n!=0),"spectrum");
                }
                void Shot(string label)
                {
                    CaptureView(preview,new Vector3(.79f,1.34f,1.24f),new Vector3(.902f,.934f,.32f),52,"pc-"+label+".jpg");
                }
                void Pad(string label)
                {
                    CaptureView(preview,new Vector3(.629f,1.064f,.756f),new Vector3(.618f,.755f,.478f),45,"pc-"+label+"-pad.jpg");
                }
                void Keyboard(string label)
                {
                    CaptureView(preview,new Vector3(1.045f,1.166f,.763f),new Vector3(1.042f,.746f,.485f),41,"pc-keys-"+label+".jpg");
                }
                var pen=rig[6].GetComponent<UdonBehaviour>();
                var mouse=rig[1].GetComponent<UdonBehaviour>();
                var ball=rig[7].GetComponent<UdonBehaviour>();
                var body=rig[7].GetComponent<Rigidbody>();
                var lights=GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>();
                if(tick==0)
                {
                    preview=new GameObject("Preview").AddComponent<Camera>();
                    preview.enabled=false;
                    mouseStart=rig[1].position;
                    ballStart=rig[7].position;
                    Check(!screen.enabled,"initial display");
                    Reach(Button(0),0);
                    Reach(mouse,0);
                    Reach(Button(2),0);
                    Reach(Button(3),0);
                    Reach(Button(4),.054f);
                    Reach(Button(5),.048f);
                    Reach(Button(6),.085f);
                    CaptureView(preview,new Vector3(1.082f,1.028f,.87f),new Vector3(1.347f,.791f,.467f),37,"pc-quest.jpg");
                    Keyboard("off");
                    Click(0); Screen(1); Shot("desktop"); Keyboard("on");
                    var panel=(Transform)desk.GetProgramVariable("panel");
                    CaptureView(preview,panel.position+panel.forward*.58f,panel.position,46,"pc-desktop-close.jpg");
                    var cube=GameObject.Find("Desk Reflection").GetComponent<ReflectionProbe>();
                    var probes=new System.Collections.Generic.List<UnityEngine.Rendering.ReflectionProbeBlendInfo>();
                    rig[0].GetComponentsInChildren<MeshRenderer>().Single(r=>r.name=="Huntsman").GetClosestReflectionProbes(probes);
                    Check(probes.Any(p=>p.probe==cube && p.weight>0),"keyboard reflection");
                    lights.Interact(); Keyboard("night"); Check(cube.intensity==0,"night reflection");
                    lights.Interact(); Check(cube.intensity>0,"day reflection");
                    Debug.Log("Verified local desk reflection and contact materials");
                    Click(2); Screen(2);
                    Click(3); Screen(3); Shot("music");
                    mouse.OnPickup(); Screen(1);
                    rig[1].position+=Vector3.up*.15f;
                    rig[1].rotation=Quaternion.Euler(0,0,180);
                    CaptureView(preview,new Vector3(.69f,1.03f,.555f),rig[1].position,50,"pc-sensor.jpg");
                    mouse.OnDrop();
                    Check(Vector3.Distance(rig[1].position,mouseStart)<.001,"mouse return");
                    CaptureView(preview,new Vector3(.81f,.998f,.834f),new Vector3(.743f,.752f,.48f),39,"pc-mouse.jpg");
                    Click(4); nextTick=Time.time+1.35f;
                }
                if(tick==1)
                {
                    Screen(4); Pad("tablet");
                    Reach(Button(4),0);
                    Check(rig[0].position.x>1.05f && rig[1].position.x>.76f && rig[3].position.z>.45f,"clearance");
                    Reach(pen,0);
                    penStart=rig[6].position;
                    aim=rig[3].position+new Vector3(0,.01f,.016f);
                    VRCPlayerApi._GetTrackingData+=Sight;
                    pen.OnPickup(); pen.OnPickupUseDown();
                }
                if(tick>=2 && tick<65)
                {
                    float a=(tick-2)*Mathf.PI/31;
                    aim=rig[3].position+new Vector3(.056f*Mathf.Sin(a),.01f,.016f+.031f*Mathf.Sin(2*a));
                }
                if(tick==65)
                {
                    pen.OnPickupUseUp(); pen.OnDrop();
                    Check(Vector3.Distance(rig[6].position,penStart)<.001,"stylus return");
                    Shot("affinity");
                    Check(root.GetComponentsInChildren<LineRenderer>().Any(l=>l.positionCount>30),"ink");
                    Debug.Log("Verified media pages, mouse, RGB, stylus and ink");
                    Click(5); nextTick=Time.time+2;
                }
                if(tick==66)
                {
                    Screen(5); angleStart=screen.sharedMaterial.GetVector("_Orbit");
                    aim=rig[7].position;
                    Reach(ball,0);
                    Pad("ball");
                }
                if(tick==68) aim+=new Vector3(.025f,0,.012f);
                if(tick==71)
                {
                    Check(angleStart!=screen.sharedMaterial.GetVector("_Orbit"),"orbit");
                    Shot("blender");
                    ball.OnPickup(); rig[7].position+=Vector3.up*.3f;
                    ball.OnDrop(); body.velocity=Vector3.forward*2;
                    nextTick=Time.time+.18f;
                }
                if(tick==72)
                {
                    Check(!body.isKinematic && body.useGravity && body.position.z>.6f,"throw");
                    VRCPlayerApi._GetTrackingData-=Sight;
                    Click(0); Screen(0); nextTick=Time.time+1.35f;
                }
                if(tick==73)
                {
                    Check(body.isKinematic && Vector3.Distance(rig[7].position,ballStart)<.001,"ball dock");
                    Debug.Log("Verified orbit, throw and power-off docking");
                    Click(6); nextTick=Time.time+1.35f;
                }
                if(tick>=74 && tick<99)
                {
                    int n=tick-74;
                    Screen(6);
                    var hits=(Collider[])desk.GetProgramVariable("keyHits");
                    Check(hits[n].enabled && Vector3.Distance(hits[n].bounds.center,keys[n].GetComponent<Renderer>().bounds.center)<.002,"key collider "+n);
                    Reach(Button(10+n),hits[n].bounds.size.x>.014f?.031f:0);
                    Click(10+n);
                    var voices=(AudioSource[])desk.GetProgramVariable("voices");
                    Check(Mathf.Abs(voices[n%6].pitch-Mathf.Pow(2,(n-12)/12f))<.001f,"pitch");
                    Check(voices[n%6].clip.loadState==AudioDataLoadState.Loaded &&
                        voices[n%6].isPlaying,"audio voice "+n);
                    if(n==12)
                    {
                        Pad("midi"); Shot("fl");
                        lights.Interact(); Screen(6); Shot("night"); lights.Interact();
                    }
                    nextTick=Time.time+.04f;
                }
                if(tick==99)
                {
                    Check(keys[24].GetComponent<Renderer>().bounds.center.y<((Collider[])desk.GetProgramVariable("keyHits"))[24].bounds.center.y-.002f,"key depression");
                    Click(4); nextTick=Time.time+.26f;
                }
                if(tick==100) { Click(5); nextTick=Time.time+.35f; }
                if(tick==101) { Click(2); nextTick=Time.time+1.4f; }
                if(tick==102)
                {
                    Screen(2);
                    Shot("video");
                    var panel=(Transform)desk.GetProgramVariable("panel");
                    CaptureView(preview,panel.position+panel.forward*.58f,panel.position,46,"pc-video-close.jpg");
                    var player=(UdonBehaviour)desk.GetProgramVariable("videoPlayer");
                    Check((bool)player.GetProgramVariable("_isLocal"),"local playback");
                    Check(((GameObject)desk.GetProgramVariable("videoUI")).GetComponentsInChildren<VRC.SDK3.Components.VRCUrlInputField>().Length>0,"URL input");
                    if(Environment.GetCommandLineArgs().Contains("-testDeskVideo"))
                    {
                        var ui=((GameObject)desk.GetProgramVariable("videoUI")).GetComponent<UdonBehaviour>();
                        var field=(VRC.SDK3.Components.VRCUrlInputField)ui.GetProgramVariable("_urlInputFieldTop");
                        ui.SendCustomEvent("SetUnityPlayerEvent");
                        field.SetUrl(new VRCUrl("http://127.0.0.1:18567/pattern.mp4"));
                        ui.SendCustomEvent("PlayUrlTop");
                        ui.SendCustomEvent("PlayUrlTopEvent");
                        nextTick=Time.time+2;
                        tick++;
                        return;
                    }
                }
                if(tick==103)
                {
                    var renderer=(Renderer)desk.GetProgramVariable("videoScreen");
                    var props=new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(props,0);
                    var frame=props.GetTexture("_MainTex");
                    if(!frame || frame.width<64) return;
                    Debug.Log($"YamaPlayer texture {frame.width} x {frame.height}");
                    ((Animator)desk.GetProgramVariable("videoControls")).SetTrigger("ToggleUI");
                    nextTick=Time.time+2;
                    tick++;
                    return;
                }
                if(tick==104)
                {
                    var panel=(Transform)desk.GetProgramVariable("panel");
                    CaptureView(preview,panel.position+panel.forward*.58f,panel.position,46,"pc-playing-close.jpg");
                    Debug.Log("Verified YamaPlayer video texture on ASUS");
                }
                if(tick>=102)
                {
                    Click(0); Screen(0);
                    var hits=(Collider[])desk.GetProgramVariable("keyHits");
                    Check(!hits.Any(h=>h.enabled) && !((GameObject)desk.GetProgramVariable("pads")).activeSelf,"piano shut down");
                    Check(Vector3.Distance(rig[1].position,mouseStart)<.001 && Vector3.Distance(rig[7].position,ballStart)<.001,"rapid switching");
                    Check(blocked==0,blocked+" inaccessible targets");
                    Debug.Log($"Verified minimum moving desk clearance to Quest {questGap*1000:F2} mm");
                    Debug.Log("Verified sight lines, 25 MIDI keys, pitches, room lighting and rapid switching");
                    EditorApplication.update-=ExerciseDesk;
                    EditorApplication.Exit(0);
                }
                tick++;
            }
            catch(Exception e) { Debug.LogException(e); EditorApplication.update-=ExerciseDesk; EditorApplication.Exit(1); }
        }
    }
}
