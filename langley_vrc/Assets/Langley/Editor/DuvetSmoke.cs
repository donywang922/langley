using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon;
using VRC.Udon.Common;

namespace Langley.Editor
{
    internal static partial class RoomWorkflow
    {
        const string QuiltTestKey="Langley.DuvetSmoke";
        static Vector3 eye, target, palmA, palmB, mattressBase;
        static bool vrTest, avatar;
        static int qt, frameQ, locked;
        static double quiltDeadline;
        static Camera bedView;
        static Texture2D readback;
        static Color[] grid;
        static float pauseUntil;
        static bool record, withinReach, desktopFold;
        static string prefix;
        static int sequence;
        static Vector3[] reference;
        static float settleAt, worstStep;
        static bool measured;
        static GameObject torso, raised;
        static float activeAt;
        static readonly Vector3 ViewOffset=new Vector3(-.49f,1.32f,2.12f);
        static readonly Vector3 ViewTarget=new Vector3(0,.09f,-.025f);
        // Intentionally render player-layer geometry with neither colliders nor
        // bones. A raised limb must be distinguished from a resting torso.
        static GameObject TestShape(string layer,Vector3 center,Vector3 size)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Sphere);
            UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
            g.layer=LayerMask.NameToLayer(layer);
            g.transform.position=mattressBase+center;
            g.transform.localScale=size;
            return g;
        }
        static VRCPlayerApi.TrackingData Pose(VRCPlayerApi p,VRCPlayerApi.TrackingDataType kind)
        {
            var v=kind==VRCPlayerApi.TrackingDataType.LeftHand?palmA:
                  kind==VRCPlayerApi.TrackingDataType.RightHand?palmB:eye;
            return new VRCPlayerApi.TrackingData(v,Quaternion.LookRotation(target-eye));
        }
        static Vector3 Read(int index)
        {
            var c=grid[index];
            return new Vector3(c.r,c.g,c.b);
        }
        static void ReadCloth(UdonBehaviour behaviour)
        {
            var prev=RenderTexture.active;
            RenderTexture.active=(RenderTexture)behaviour.GetProgramVariable("state");
            readback.ReadPixels(new Rect(0,0,32,65),0,0,false);
            readback.Apply();
            grid=readback.GetPixels();
            RenderTexture.active=prev;
            // D3D readback may invert the storage rows relative to Texture.Load.
            if(grid[2].a<0)
            {
                var copy=(Color[])grid.Clone();
                for(int y=0;y<65;y++) Array.Copy(copy,32*(64-y),grid,32*y,32);
            }
        }
        static void Stats(string stage)
        {
            var bounds=new Bounds(Read(0),Vector3.zero);
            float stretch=0,min=99, strain=0;
            int edges=0;
            void Edge(float ratio){ stretch=Mathf.Max(stretch,ratio); strain+=Mathf.Max(0,ratio-1); edges++; }
            int bad=0;
            var data=Enumerable.Range(0,1024).Select(Read).ToArray();
            for(int i=0;i<data.Length;i++)
            {
                Vector3 p=data[i];
                if(float.IsNaN(p.sqrMagnitude) || p.y<.0379f || p.y>1.181f || Mathf.Abs(p.x)>.723f || Mathf.Abs(p.z)>.965f)
                    throw new Exception($"Invalid duvet node {i} {p:F4}");
                bounds.Encapsulate(p);
                if(i%32>0) Edge((data[i]-data[i-1]).magnitude/.054f);
                if(i>31) Edge((data[i]-data[i-32]).magnitude/.062f);
                for(int j=0;j<i;j++)
                {
                    if(Mathf.Abs(i%32-j%32)<=1 && Mathf.Abs(i/32-j/32)<=1) continue;
                    float d=(p-data[j]).sqrMagnitude;
                    min=Mathf.Min(min,d);
                    if(d<.035f*.035f) {
                        if(bad<3) Debug.Log($"Close pair {i%32},{i/32} and {j%32},{j/32} at {p:F3} vs {data[j]:F3}");
                        bad++;
                    }
                }
            }
            Debug.Log($"Cloth {stage}: range {bounds.min:F3} to {bounds.max:F3}, ratio={stretch:F3} meanStretch={100*strain/edges:F3}% closest={Mathf.Sqrt(min):F4} overlaps={bad} grab={Read(2049):F2}");
            if(bad>8 || stretch>2.5f || min<.0001f)
                throw new Exception("Severe overlap or stretching during "+stage);
        }
        // Read back the actual padded surfaces, including the procedural wrinkles.
        // Blender/check_duvet.py tests these triangles instead of just the solver particles.
        static void SaveDuvetSurface(GameObject obj,string sample)
        {
            var src=obj.GetComponent<MeshRenderer>().sharedMaterial;
            var m=new Material(Shader.Find("Hidden/Langley/CheckDuvet"));
            var prev=RenderTexture.active;
            var rt=RenderTexture.GetTemporary(63,126,0,RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
            var tex=new Texture2D(63,126,TextureFormat.RGBAFloat,false,true);
            try
            {
                m.SetTexture("_State",src.GetTexture("_State"));
                m.SetTexture("_Rest",src.GetTexture("_Rest"));
                m.SetFloat("_Live",src.GetFloat("_Live"));
                Graphics.Blit(null,rt,m);
                RenderTexture.active=rt;
                tex.ReadPixels(new Rect(0,0,63,126),0,0,false);
                var pixels=tex.GetPixels();
                using var file=new System.IO.BinaryWriter(System.IO.File.Create(OutputPath(sample+".quilt")));
                for(int y=0;y<126;y++)
                for(int x=0;x<63;x++)
                {
                    var p=pixels[(pixels[0].a>0?125-y:y)*63+x];
                    if(p.a!=y) throw new Exception("Invalid quilt readback");
                    file.Write(p.r);
                    file.Write(p.g);
                    file.Write(p.b);
                }
            }
            finally
            {
                RenderTexture.active=prev;
                RenderTexture.ReleaseTemporary(rt);
                UnityEngine.Object.DestroyImmediate(tex);
                UnityEngine.Object.DestroyImmediate(m);
            }
        }

        public static void TestDuvet()
        {
            if(!Application.isBatchMode) throw new Exception("Batch mode only");
            OpenOrCreateRoom();
            SessionState.SetBool(QuiltTestKey,true);
            EditorApplication.isPlaying=true;
        }
        [InitializeOnLoadMethod]
        static void ResumeQuiltTest()
        {
            if(!SessionState.GetBool(QuiltTestKey,false)) return;
            SessionState.EraseBool(QuiltTestKey);
            quiltDeadline=EditorApplication.timeSinceStartup+180;
            EditorApplication.update+=ExerciseQuilt;
        }
        static void ExerciseQuilt()
        {
            try
            {
                if(EditorApplication.timeSinceStartup>quiltDeadline) throw new TimeoutException("Duvet tick "+qt);
                if(!EditorApplication.isPlaying || Time.time<3 || frameQ==Time.frameCount || Networking.LocalPlayer==null) return;
                frameQ=Time.frameCount;
                if(record && bedView && (qt>0 || Time.time>=settleAt))
                    CaptureView(bedView,mattressBase+ViewOffset,mattressBase+ViewTarget,57,$"{prefix}frames/{sequence++:D4}.jpg");
                if(Time.time<pauseUntil) return;
                var g=GameObject.Find(DuvetRoot);
                var u=g.GetComponent<UdonBehaviour>();
                void Check(bool success,string what){ if(!success) throw new Exception("Duvet tick "+qt+" "+what); }
                void Capture(string stage){
                    ReadCloth(u);
                    SaveDuvetSurface(g,prefix+"-"+stage);
                    CaptureView(bedView,mattressBase+new Vector3(-.31f,1.21f,.11f),mattressBase+new Vector3(-.31f,.12f,0),78,prefix+"-top-"+stage+".jpg");
                    Stats(stage);
                    bedView.cullingMask=1;
                    CaptureView(bedView,mattressBase+ViewOffset,mattressBase+ViewTarget,57,prefix+"-"+stage+".jpg");
                    if(record) Debug.Log($"Duvet frame {sequence} {stage}");
                }
                void Event(bool value, HandType hand=HandType.RIGHT)
                    =>u.RunInputEvent(vrTest?"_inputGrab":"_inputUse",new UdonInputEventArgs(value,hand));

                if(qt==0 && !bedView)
                {
                    var args=Environment.GetCommandLineArgs();
                    record=args.Contains("-recordDuvet");
                    withinReach=args.Contains("-withinReach");
                    if(args.Contains("-vbd") || args.Contains("-pbd"))
                        u.SetProgramVariable("useVBD",args.Contains("-vbd"));
                    prefix=(bool)u.GetProgramVariable("useVBD")?"vbd":"pbd";
                    if(withinReach) prefix+="-near";
                    Debug.Log("Duvet mode "+prefix);
                    u.Interact();
                    u.Interact();
                    Time.captureFramerate=30;
                    bedView=new GameObject("Bed camera").AddComponent<Camera>();
                    bedView.enabled=false;
                    readback=new Texture2D(32,65,TextureFormat.RGBAFloat,false,true);
                    mattressBase=g.transform.position;
                    eye=mattressBase+new Vector3(-1.02f,1.08f,.64f);
                    target=mattressBase;
                    palmA=palmB=eye;
                    VRCPlayerApi._GetTrackingData+=Pose;
                    VRCPlayerApi._GetBonePosition+=(p,b)=>Vector3.zero;
                    VRCPlayerApi._GetPosition+=p=>avatar?mattressBase:mattressBase+new Vector3(1.28f,0,0);
                    VRCPlayerApi._IsUserInVR+=p=>vrTest;
                    settleAt=Time.time+2.3f;
                    if(args.Contains("-foldLeft"))
                    {
                        u.Interact();
                        prefix+="-fold";
                        qt=100;
                    }
                    pauseUntil=settleAt;
                    return;
                }
                if(qt>=100)
                {
                    // Reproduce a low drag across the flat duvet, then lift straight up.
                    if(qt==100)
                    {
                        Capture("start");
                        vrTest=!desktopFold;
                        palmA=mattressBase+Read(desktopFold?10*32+2:16*32);
                        if(desktopFold)
                        {
                            eye=mattressBase+new Vector3(-.35f,1.15f,-.86f);
                            target=palmA;
                        }
                        Debug.Log($"Duvet edge {palmA-mattressBase:F3}");
                        Event(true,desktopFold?HandType.RIGHT:HandType.LEFT);
                    }
                    if(qt==101)
                    {
                        ReadCloth(u);
                        var pick=Read(desktopFold?2049:2048);
                        Check(pick.x>=0 && pick.y>=0,"edge grab");
                        locked=Mathf.RoundToInt(pick.x+32*pick.y);
                    }
                    if(desktopFold)
                    {
                        if(qt<=130) target+=new Vector3(.021f,0,.004f);
                        else if(qt<=158) target+=new Vector3(.002f,.029f,.008f);
                    }
                    else if(qt>100 && qt<=130)
                        palmA=Vector3.MoveTowards(palmA,mattressBase+new Vector3(0,.042f,0),.026f);
                    if(!desktopFold && qt>130 && qt<=158) palmA.y+=.023f;
                    if(qt>100 && qt<=158 && qt%2==0)
                    {
                        ReadCloth(u);
                        Debug.Log($"Drag {qt} target {(desktopFold?target:palmA)-mattressBase:F3} actual {Read(locked):F3}");
                        SaveDuvetSurface(g,prefix+"-move"+qt);
                    }
                    if(qt==130) Capture("middle");
                    if(qt==158)
                    {
                        Capture("up");
                        Check(Read(locked).y>.5f,"edge failed to lift");
                        Event(false,desktopFold?HandType.RIGHT:HandType.LEFT);
                        pauseUntil=Time.time+2;
                    }
                    if(qt==159)
                    {
                        Capture("end");
                        if(!desktopFold)
                        {
                            desktopFold=true;
                            prefix=prefix.Replace("-fold","-desktop-fold");
                            u.Interact();
                            u.Interact();
                            pauseUntil=Time.time+2.3f;
                            qt=100;
                            return;
                        }
                        EditorApplication.update-=ExerciseQuilt;
                        EditorApplication.Exit(0);
                    }
                    qt++;
                    return;
                }
                if(qt==0 && !record && !measured)
                {
                    if(Time.time<settleAt) return;
                    ReadCloth(u);
                    if(reference==null) reference=Enumerable.Range(0,1024).Select(Read).ToArray();
                    for(int j=0;j<1024;j++)
                        worstStep=Mathf.Max(worstStep,Vector3.Distance(Read(j),Read(j+1024)));
                    if(Time.time<settleAt+4) return;
                    var drift=Enumerable.Range(0,1024).Select(j=>Vector3.Distance(Read(j),reference[j])).ToArray();
                    Debug.Log($"Duvet drift in 4s: max {1000*drift.Max():F3}mm mean {1000*drift.Average():F3}mm worst step {1000*worstStep:F3}mm");
                    if(drift.Max()>.0001f) throw new Exception("Resting duvet moved");
                    measured=true;
                    activeAt=Time.time;
                    worstStep=0;
                }
                if(qt==0 && !record)
                {
                    // Keep the solver awake by moving an unrendered hand
                    // beside the bed. This tests friction independently of sleep.
                    palmA=mattressBase+new Vector3(.92f,.8f,.2f*Mathf.Sin(6*Time.time));
                    ReadCloth(u);
                    for(int j=0;j<1024;j++)
                        worstStep=Mathf.Max(worstStep,Vector3.Distance(Read(j),Read(j+1024)));
                    if(Time.time<activeAt+4) return;
                    var slip=Enumerable.Range(0,1024).Select(j=>Vector3.Distance(Read(j),reference[j])).ToArray();
                    Debug.Log($"Duvet awake in 4s: max {1000*slip.Max():F3}mm mean {1000*slip.Average():F3}mm worst step {1000*worstStep:F3}mm");
                    Check(slip.Average()<.001f && slip.Max()<.012f && worstStep<.003f,"persistent slip or jitter");
                    palmA=eye;
                }
                if(qt==0)
                {
                    Capture("rest");
                    target=mattressBase+Read(16*32+3);
                    Event(true);
                    pauseUntil=Time.time+1.15f;
                }
                if(qt==1)
                {
                    ReadCloth(u);
                    var pick=Read(2049);
                    Debug.Log($"Desktop pick {pick:F3} at {target}");
                    Check(pick.x>=0 && pick.y>=0,"missed sight line");
                    locked=Mathf.RoundToInt(pick.x+32*pick.y);
                }
                if(qt>1 && qt<=32) target+=new Vector3(.011f,.015f,0);
                if(qt==34)
                {
                    Capture("pull");
                    Check(Read(locked).y>.28f,"desktop grip did not lift");
                    Event(false);
                    pauseUntil=Time.time+1.15f;
                }
                if(qt==35)
                {
                    Capture("drop");
                    Check(Read(2049).x<0,"grip stuck");
                    u.Interact();
                    pauseUntil=Time.time+1.1f;
                }
                if(qt==36)
                {
                    Capture("flat");
                    reference=Enumerable.Range(0,1024).Select(Read).ToArray();
                    vrTest=true;
                    palmA=mattressBase+Read(12*32+5);
                    palmB=mattressBase+Read(20*32+21);
                    Event(true,HandType.LEFT); Event(true);
                    pauseUntil=Time.time+.1f;
                }
                if(qt==37){
                    ReadCloth(u);
                    Debug.Log($"VR picks {Read(2048):F2} {Read(2049):F2}");
                    Check(Read(2048).x>=0 && Read(2049).x>=0,"two-hand grab");
                }
                if(qt>37 && qt<=66){
                    palmA+=new Vector3(withinReach ? .003f:-.023f,.012f,0);
                    palmB+=new Vector3(withinReach ? -.002f:.004f,.019f,0);
                }
                if(qt==67)
                {
                    Capture("both");
                    var actual=mattressBase+Read(20*32+21);
                    var leftGoal=palmA-mattressBase;
                    leftGoal.x=Mathf.Clamp(leftGoal.x,-.718f,.718f);
                    Debug.Log($"Duvet left grip deviation from bed-clamped target {1000*Vector3.Distance(Read(12*32+5),leftGoal):F2}mm");
                    Debug.Log($"Duvet right lift {actual.y-mattressBase.y:F3}, grip error {1000*Vector3.Distance(actual,palmB):F2}mm");
                    if(withinReach)
                    {
                        Check(Vector3.Distance(Read(12*32+5),leftGoal)<.015f,"left hand lost contact");
                        Check(Vector3.Distance(actual,palmB)<.015f,"right hand lost contact");
                    }
                    Check(Read(20*32+21).y>.33f,"VR lift");
                    float slide=Enumerable.Range(0,32).Where(j=>reference[j].y<.058f)
                        .Select(j=>Vector2.Distance(new Vector2(reference[j].x,reference[j].z),new Vector2(Read(j).x,Read(j).z))).DefaultIfEmpty(1).Average();
                    Debug.Log($"Duvet head edge mean shift during two-hand lift {slide*1000:F2}mm");
                    Check(slide<.08f,"bed edge slipped during lift");
                    Event(false); Event(false,HandType.LEFT);
                    palmA=palmB=eye;
                    vrTest=false;
                    pauseUntil=Time.time+2.1f;
                    settleAt=Time.time+4.1f;
                    reference=null;
                }
                if(qt==68 && !record)
                {
                    ReadCloth(u);
                    if(reference==null) reference=Enumerable.Range(0,1024).Select(Read).ToArray();
                    palmA=mattressBase+new Vector3(.92f,.8f,.2f*Mathf.Sin(6*Time.time));
                    if(Time.time<settleAt) return;
                    var after=Enumerable.Range(0,1024).Select(j=>Vector3.Distance(Read(j),reference[j])).ToArray();
                    Debug.Log($"Duvet after release, reawakened for 2s: mean {1000*after.Average():F3}mm max {1000*after.Max():F3}mm");
                    Check(after.Max()<.012f && after.Average()<.001f,"release kept moving");
                    palmA=eye;
                }
                if(qt==68)
                {
                    Capture("release");
                    Check(Read(2048).x<0 && Read(2049).x<0 && Enumerable.Range(0,1024).Max(k=>Read(k).y)<.45f,"two-hand release");
                    u.Interact();
                    avatar=true;
                    torso=TestShape("PlayerLocal",new Vector3(.05f,.123f,-.22f),new Vector3(.46f,.32f,.89f));
                    raised=TestShape("Player",new Vector3(-.43f,.74f,.46f),new Vector3(.27f,.24f,.33f));
                    eye=mattressBase+new Vector3(0,.154f,-.60f);
                    pauseUntil=Time.time+.85f;
                }
                if(qt==69){ u.Interact(); pauseUntil=Time.time+1.15f; }
                if(qt==70)
                {
                    Capture("body");
                    var points=Enumerable.Range(0,1024).Select(Read).ToArray();
                    float Peak(float x,float z)=>points.Where(p=>Mathf.Abs(p.x-x)<.10f && Mathf.Abs(p.z-z)<.10f).Max(p=>p.y);
                    Debug.Log($"Duvet optical contact {Peak(.05f,-.22f):F3}, under raised limb {Peak(-.43f,.46f):F3}, opposite {Peak(.05f,.52f):F3}");
                    Check(Peak(.05f,-.22f)>.285f && Peak(-.43f,.46f)<.239f && Peak(.05f,.52f)<.235f,"optical body collision");
                    // Switch the upper limb from hovering to resting on the sheet.
                    palmB=raised.transform.position=mattressBase+new Vector3(-.43f,.12f,.46f);
                    pauseUntil=Time.time+.9f;
                }
                if(qt==71)
                {
                    Capture("arm");
                    var limb=Enumerable.Range(0,1024).Select(Read).Where(p=>Mathf.Abs(p.x+.43f)<.09f && Mathf.Abs(p.z-.46f)<.09f).Max(p=>p.y);
                    Debug.Log($"Duvet lowered limb {limb:F3}");
                    Check(limb>.215f,"remote player geometry");
                    torso.SetActive(false);
                    raised.SetActive(false);
                    avatar=false;
                    eye=palmB=mattressBase+new Vector3(-1.02f,1.08f,.64f);
                    pauseUntil=Time.time+1.55f;
                }
                if(qt==72)
                {
                    Capture("clear");
                    float remaining=Enumerable.Range(0,1024).Max(k=>Read(k).y);
                    Debug.Log($"Duvet after bodies removed {remaining:F3}");
                    Check(remaining<.25f,"phantom collider after departure");
                    GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>().Interact();
                    u.Interact(); pauseUntil=Time.time+1.8f;
                }
                if(qt==73)
                {
                    Capture("night");
                    GameObject.Find("Ceiling switch").GetComponent<UdonBehaviour>().Interact();
                    Debug.Log("Verified duvet desktop and VR grab, release, self contact, bed limits, reset, avatar and lamp");
                    if(Environment.GetCommandLineArgs().Contains("-includeFold"))
                    {
                        u.Interact();
                        prefix+="-fold";
                        qt=100;
                        pauseUntil=Time.time+2.3f;
                        return;
                    }
                    EditorApplication.update-=ExerciseQuilt;
                    EditorApplication.Exit(0);
                }
                qt++;
            }
            catch(Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update-=ExerciseQuilt;
                EditorApplication.Exit(1);
            }
        }
    }
}
