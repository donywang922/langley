using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;
using VRC.Udon;

namespace Langley.Unified.Editor
{
    public static class LangleyUnifiedSmoke
    {
        private const string TestKey = "LangleyUnified.PlaySmoke";
        private const string ScenePath = "Assets/LangleyUnified/Scenes/LangleyRoom_Unified.unity";
        private static int step;
        private static float next;
        private static double limit;

        public static void RunPlaySmoke()
        {
            if (!Application.isBatchMode) throw new Exception("Batch only");
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            SessionState.SetBool(TestKey, true);
            EditorApplication.isPlaying = true;
        }

        [InitializeOnLoadMethod]
        private static void Resume()
        {
            if (!SessionState.GetBool(TestKey, false)) return;
            SessionState.EraseBool(TestKey);
            limit = EditorApplication.timeSinceStartup + 180;
            next = 2.5f;
            step = 0;
            EditorApplication.update += Exercise;
        }

        private static Transform FindObj(string name)
        {
            var go = GameObject.Find(name);
            if (go) return go.transform;
            foreach (var r in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
            {
                foreach (var t in r.GetComponentsInChildren<Transform>(true))
                    if (t.name == name) return t;
            }
            return null;
        }

        private static UdonBehaviour UdonOf(string name)
        {
            var t = FindObj(name);
            if (!t) throw new Exception("Missing object: " + name);
            var u = t.GetComponent<UdonBehaviour>();
            if (!u) throw new Exception("Missing UdonBehaviour on: " + name);
            return u;
        }

        private static void Check(bool ok, string msg)
        {
            if (!ok) throw new Exception($"SMOKE_FAIL step={step} {msg}");
        }

        private static void Exercise()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > limit) throw new TimeoutException("Smoke timeout at step " + step);
                if (!EditorApplication.isPlaying || Time.time < next || Networking.LocalPlayer == null) return;
                next = Time.time + 0.42f;

                Transform T(string path)
                {
                    if (!path.Contains("/")) return FindObj(path);
                    var parts = path.Split('/');
                    var cur = FindObj(parts[0]);
                    for (int i = 1; i < parts.Length && cur; i++) cur = cur.Find(parts[i]);
                    return cur;
                }
                UdonBehaviour B(string path) => T(path).GetComponent<UdonBehaviour>();
                Color Cable(int row, int column)
                {
                    var state = (RenderTexture)T("Cable_手柄/Part0").GetComponent<Renderer>().sharedMaterial.GetTexture("_State");
                    var old = RenderTexture.active;
                    var tex = new Texture2D(24,8,TextureFormat.RGBAFloat,false,true);
                    try
                    {
                        RenderTexture.active = state;
                        tex.ReadPixels(new Rect(0,0,24,8),0,0);
                        var value = tex.GetPixel(column,row);
                        Debug.Log($"[LangleyUnifiedSmoke] cord {row} {column} {value:F5}");
                        return value;
                    }
                    finally { RenderTexture.active = old; UnityEngine.Object.DestroyImmediate(tex); }
                }
                Vector3 CordPoint(int row, int column)
                {
                    var p = Cable(row, column);
                    return new Vector3(p.r, p.g, p.b);
                }
                void CheckPlug(int row, Transform socket)
                {
                    var axis = CordPoint(row,22) - CordPoint(row,23);
                    Check(axis.magnitude > .01f && Vector3.Angle(axis, socket.forward) < 1f, "cord outlet " + row);
                }
                // A scripted pickup has no tracked hand to update the kinematic body.
                // Keep PhysX in sync when leaving a constraint between editor ticks.
                void PlaceForDrop(string name, Vector3 position)
                {
                    var target = T(name);
                    var rb = target.GetComponent<Rigidbody>();
                    rb.position = position;
                    rb.rotation = Quaternion.identity;
                    target.SetPositionAndRotation(position, Quaternion.identity);
                    Physics.SyncTransforms();
                }
                void DoPickup(string path) { foreach (var u in T(path).GetComponents<UdonBehaviour>()) u.OnPickup(); }
                void DoDrop(string path) { foreach (var u in T(path).GetComponents<UdonBehaviour>()) u.OnDrop(); }
                void DoUseDown(string path) { foreach (var u in T(path).GetComponents<UdonBehaviour>()) u.OnPickupUseDown(); }
                void DoUseUp(string path) { foreach (var u in T(path).GetComponents<UdonBehaviour>()) u.OnPickupUseUp(); }
                bool Seated(string k) => (bool)B(k).GetProgramVariable("docked");
                void Return(string k)
                {
                    var p = (Transform)B(k).GetProgramVariable("socket");
                    T(k).position = p.position;
                    B(k).OnDrop();
                }

                var light = UdonOf("Ceiling switch");
                void CheckLight(bool night)
                {
                    var targets = ((Array)light.GetProgramVariable("listeners")).Cast<UdonBehaviour>().ToArray();
                    Check(targets.Length == 7, "listeners=" + targets.Length);
                    foreach (var b in targets)
                    {
                        if (b.TryGetProgramVariable("blades", out var blades) && blades is Renderer slats)
                            Check(slats.sharedMaterial == (Material)b.GetProgramVariable(night ? "night" : "day"), "blinds material");
                        else if (b.TryGetProgramVariable("cloth", out var cloth) && cloth is Material cover)
                            Check((cover.GetFloat("_Dusk") > 0.5f) == night, "duvet night");
                        else
                        {
                            if (!b.TryGetProgramVariable("dark", out var state)) state = b.GetProgramVariable("night");
                            Check((bool)state == night, "lighting " + b.name);
                        }
                    }
                    Check(Mathf.Abs(Shader.GetGlobalFloat("_UdonLangleyNight") - (night ? 1f : 0f)) < 0.01f, "global night float");
                    Check(FindObj("Ceiling diffuser").GetComponent<Light>().enabled == !night, "ceiling diffuser mixed light toggle");
                }

                var desk = UdonOf("Desk Interaction");
                var rig = (Transform[])desk.GetProgramVariable("rig");
                void ClickDesk(int id)
                {
                    desk.GetComponentsInChildren<UdonBehaviour>()
                        .Single(b => b.GetComponent<BoxCollider>() && !b.GetComponent<Rigidbody>() && !b.GetComponent<Canvas>() && b.GetProgramVariable("action") is int n && n == id)
                        .Interact();
                }

                Debug.Log("[LangleyUnifiedSmoke] STEP " + step);
                switch (step++)
                {
                    case 0:
                    {
                        // Floor & Furniture & BedCollision checks
                        var bed = FindObj("BedFrame").gameObject;
                        var mat = FindObj("Mattress").gameObject;
                        Check(bed.layer == 0 && mat.layer == 0, "bed default solid");
                        Check(Physics.GetIgnoreLayerCollision(17, 10) && Physics.GetIgnoreLayerCollision(17, 9) && !Physics.GetIgnoreLayerCollision(17, 13), "walkthrough matrix");
                        B("Bed collision").Interact();
                        Check(bed.layer == 17 && mat.layer == 17, "bed pass mode");
                        B("Bed collision").Interact();
                        Check(bed.layer == 0 && mat.layer == 0, "bed solid restored");

                        // Screwdriver 3-stage physical velocity pop-out!
                        Check(Seated("Tray") && Seated("Driver"), "screwdriver initial");
                        B("Sleeve").OnPickup();
                        T("Sleeve").position += Vector3.right * 0.06f;
                        B("Sleeve").OnPickupUseDown();
                        next = Time.time + 0.12f;
                        break;
                    }
                    case 1:
                    {
                        var trayRb = T("Tray").GetComponent<Rigidbody>();
                        Check(!Seated("Tray") && Seated("Driver") && !trayRb.isKinematic && T("Tray").position.y > T("Sleeve").position.y + 0.04f, $"tray physics eject kin={trayRb.isKinematic} y={T("Tray").position.y:F3}");
                        Check(Vector3.Distance(T("Driver").position, ((Transform)B("Driver").GetProgramVariable("socket")).position) < 0.015f, "driver follows tray");
                        B("Tray").OnPickup();
                        B("Tray").OnPickupUseDown();
                        next = Time.time + 0.12f;
                        break;
                    }
                    case 2:
                    {
                        var drvRb = T("Driver").GetComponent<Rigidbody>();
                        Check(!Seated("Driver") && !drvRb.isKinematic, "driver physics eject");
                        B("Driver").OnPickup(); Return("Tray"); Return("Driver");
                        Check(Seated("Tray") && Seated("Driver"), "re-seat tray first");
                        B("Sleeve").OnPickupUseDown(); B("Tray").OnPickup(); B("Tray").OnPickupUseDown();
                        next = Time.time + 0.12f;
                        break;
                    }
                    case 3:
                    {
                        B("Driver").OnPickup(); Return("Driver"); Return("Tray");
                        Check(Seated("Tray") && Seated("Driver"), "re-seat driver first");
                        B("Sleeve").OnDrop();
                        // Caliper Box + Caliper
                        DoPickup("Case"); DoUseDown("Case");
                        break;
                    }
                    case 4:
                    {
                        Check(T("Caliper").gameObject.activeInHierarchy, "caliper visible on case open");
                        DoPickup("Caliper"); DoUseDown("Caliper");
                        break;
                    }
                    case 5:
                    {
                        Check(T("Caliper/Part10").localPosition.x > 0.14f, "caliper jaw slide");
                        DoDrop("Caliper"); DoUseUp("Case"); DoUseDown("Case");
                        Check(!T("Caliper").gameObject.activeSelf, "caliper hidden on case close");
                        // Notebook + Dell Portable
                        B("Notebook").Interact();
                        B("Dell accessories").Interact();
                        next += 0.7f;
                        break;
                    }
                    case 6:
                    {
                        Check(Quaternion.Angle(T("Notebook/Lid").localRotation, Quaternion.Euler(108, 0, 0)) < 1.5f
                            && T("Gemini/Gemini RGB").GetComponent<Camera>().enabled
                            && T("Gemini/Gemini Depth").GetComponent<Camera>().enabled, "notebook+gemini rgb+depth");
                        var nbMat = T("Notebook/Lid/Part11").GetComponent<Renderer>().material;
                        Check(nbMat.GetFloat("_On") > 0.5f && nbMat.GetVector("_ImuAccel").magnitude > 5f, "orbbec 4-panel on+imu");
                        Check(T("DebianScreen").gameObject.activeSelf && T("PortableMonitor_Display").localPosition.z < 0f, "dell unfold debian");
                        B("Notebook").Interact();
                        B("Dell accessories").Interact();
                        // TI84 + Brother + Night Light Switch
                        B("TI84").OnPickup(); B("TI84").OnPickupUseDown();
                        B("Brother/Machine power").Interact();
                        light.Interact();
                        break;
                    }
                    case 7:
                    {
                        CheckLight(true);
                        Check(FindObj("Room Reflection").GetComponent<ReflectionProbe>().intensity == 0f, "night probe off");
                        var tiMpb = new MaterialPropertyBlock();
                        var tiRen = T("TI84/Part0/TI84_Plus_CE").GetComponent<Renderer>();
                        tiRen.GetPropertyBlock(tiMpb);
                        float tiOn = tiMpb.GetFloat("_On");
                        float tiProg = tiMpb.GetFloat("_Progress");
                        Check(T("TI84/Part10").localPosition.z < -0.1f && tiOn > 0.5f && tiProg > 0.01f, $"ti84 slide+lcd z={T("TI84/Part10").localPosition.z:F3} on={tiOn:F2} prog={tiProg:F2}");
                        var brMpb = new MaterialPropertyBlock();
                        T("Brother/Part1/SewingMachine_Brother_HC3010.002").GetComponent<Renderer>().GetPropertyBlock(brMpb);
                        Check(brMpb.GetColor("_EmissionColor").r > 0.8f, "brother lcd+led3");
                        // Infrared subtle night red glow: on when room lights off & resting, off when picked up!
                        var irRen = T("Infrared/Part0/Visual_m33/m33").GetComponent<Renderer>();
                        var irMpb = new MaterialPropertyBlock();
                        irRen.GetPropertyBlock(irMpb);
                        Check(irMpb.GetColor("_EmissionColor").r > 0.1f, "infrared night red glow on");
                        var irUdon = T("Infrared").GetComponents<UdonBehaviour>();
                        foreach (var u in irUdon) u.SendCustomEvent("OnPickup");
                        irRen.GetPropertyBlock(irMpb);
                        Check(irMpb.GetColor("_EmissionColor").r < 0.01f, "infrared red glow off on pickup");
                        foreach (var u in irUdon) u.SendCustomEvent("OnDrop");
                        irRen.GetPropertyBlock(irMpb);
                        Check(irMpb.GetColor("_EmissionColor").r > 0.1f, "infrared red glow restored on drop");
                        // Test clickable Sewing Pedal!
                        B("Pedal").Interact();
                        Check((bool)B("Brother/Machine power").GetProgramVariable("clickPushed"), "sewing pedal clickable toggle on");
                        B("Pedal").Interact();
                        Check(!(bool)B("Brother/Machine power").GetProgramVariable("clickPushed"), "sewing pedal clickable toggle off");
                        // Test Ikea collider does not engulf Odd magnet!
                        Check(T("Ikea").GetComponent<Collider>().bounds.max.z < T("Odd").GetComponent<Collider>().bounds.min.z, "ikea collider clears magnets");
                        light.Interact();
                        B("TI84").OnDrop();
                        // Magnets: picking up MIDDLE magnet (Round) MUST immediately release SquareMag so it NEVER floats!
                        B("Round").OnPickup();
                        Check(B("SquareMag").GetProgramVariable("attached") == null && !T("SquareMag").GetComponent<Rigidbody>().isKinematic, "magnet middle pickup releases top magnet (no float)");
                        T("Round").position = new Vector3(1f, 1.2f, 1f);
                        B("Odd").OnPickup(); B("SquareMag").OnPickup();
                        break;
                    }
                    case 8:
                    {
                        CheckLight(false);
                        Check(FindObj("Room Reflection").GetComponent<ReflectionProbe>().intensity > 0f, "day probe on");
                        T("Odd").position = T("Round").position + T("Round").up * 0.014f;
                        T("SquareMag").position = T("Round").position - T("Round").up * 0.014f;
                        B("Odd").OnDrop(); B("SquareMag").OnDrop();
                        break;
                    }
                    case 9:
                    {
                        Check(B("Odd").GetProgramVariable("attached") != null && B("SquareMag").GetProgramVariable("attached") != null, "magnet stack");
                        Check(Vector3.Distance(T("Odd").position, T("SquareMag").position) > 0.008f, "magnet no overlap");
                        // Let the newly enabled UdonBehaviour receive OnEnable before checking the player.
                        ClickDesk(3);
                        // FlexLead cable
                        B("Gamepad").OnPickup(); T("Gamepad").position += Vector3.up * 0.25f;
                        break;
                    }
                    case 10:
                    {
                        var padTip = Cable(0,23);
                        Check(padTip.a > .99f && Mathf.Abs(padTip.g - 1.00234f) < .004f, "gamepad GPU endpoint");
                        Check(Cable(0,12).g > 0f, "gamepad Verlet integration");
                        CheckPlug(0,T("Gamepad/Anchor 手柄"));
                        B("Gamepad").OnDrop();
                        B("Brother/Machine power").Interact();
                        Check(!T("Gemini/Gemini RGB").GetComponent<Camera>().enabled && !T("Gemini/Gemini Depth").GetComponent<Camera>().enabled, "gemini rgb+depth off");
                        // Test Music Player (Page 3): World-Space UI active + draggable Slider seek + Play/Pause!
                        var musUiComp = (Component)desk.GetProgramVariable("musicUI");
                        var musUi = musUiComp ? musUiComp.gameObject : null;
                        var musUdon = musUi ? musUi.GetComponent<UdonBehaviour>() : null;
                        var musSrc = musUdon ? (AudioSource)musUdon.GetProgramVariable("musicSource") : null;
                        Check(musUi && musUi.activeInHierarchy && musSrc && musSrc.isPlaying, "music player UI active + Rimmas playing");
                        var musSlider = musUi.GetComponentInChildren<UnityEngine.UI.Slider>(true);
                        Check(musSlider && musUdon, "music player UI slider+udon present");
                        musSlider.value = 0.5f;
                        musUdon.SendCustomEvent("OnSeekChanged");
                        Check(musSrc.time > 100f && musSrc.time < 190f, $"music slider seek worked t={musSrc.time:F1}s");
                        musUdon.SendCustomEvent("OnPlayPauseClick");
                        Check(!musSrc.isPlaying, "music UI pause button");
                        musUdon.SendCustomEvent("OnPlayPauseClick");
                        Check(musSrc.isPlaying, "music UI resume button");
                        // Test WallMirror sweep animation!
                        var mirBtn = UdonOf("Mirror button");
                        mirBtn.Interact();
                        Check(T("Bed wall mirror/Reflection").gameObject.activeInHierarchy && (bool)mirBtn.GetProgramVariable("sweeping"), "mirror sweep animation active");
                        // Meter toggle switch (pure Animator) + pendulum + Workstation MIDI (Page 6 stops music & deploys MiniLab)
                        DoPickup("Meter"); DoUseDown("Meter");
                        T("Meter").position += new Vector3(.44f,.38f,.07f);
                        ClickDesk(6);
                        Check(!musSrc.isPlaying && !musUi.activeInHierarchy, "music stops & UI hides on MIDI switch");
                        next += 1.5f;
                        break;
                    }
                    case 11:
                    {
                        Check(!(bool)B("Brother/Machine power").GetProgramVariable("queued"), "sewing motor off");
                        Check(Cable(0,23).a == 0f, "gamepad return");
                        Check(T("Meter/Part10").localPosition.magnitude > 0.05f, "meter probe swing");
                        var redBob = T("Meter/RedHangPivot").GetComponent<PositionConstraint>().GetSource(0).sourceTransform;
                        var blackBob = T("Meter/BlackHangPivot").GetComponent<PositionConstraint>().GetSource(0).sourceTransform;
                        Check(redBob != blackBob && redBob.GetComponent<SpringJoint>() && blackBob.GetComponent<SpringJoint>(),
                            "separate meter pendulums");
                        Check(Vector3.Distance(redBob.position,blackBob.position) > .025f, "probe spacing");
                        var leads = T("Meter").GetComponents<UdonBehaviour>().First(b => b.GetProgramVariable("solver") is Material);
                        foreach (int row in new[]{2,3})
                        {
                            var tip = Cable(row,23);
                            var line = T(row == 2 ? "Meter/Part10/RedLine" : "Meter/Part20/BlackLine");
                            var rest = (Texture2D)line.GetComponent<Renderer>().sharedMaterial.GetTexture("_Rest");
                            Color localTip = rest.GetPixel(255,row);
                            var mount = (Transform)leads.GetProgramVariable(row == 2 ? "probeRed" : "probeBlack");
                            var expected = mount.TransformPoint((Vector3)leads.GetProgramVariable(row == 2 ? "redRest" : "blackRest"));
                            Check(tip.a > .99f && Vector3.Distance(new Vector3(tip.r,tip.g,tip.b),expected)<.035f, "probe follows pen "+row);
                            Check(Vector3.Distance(line.TransformPoint(new Vector3(localTip.r,localTip.g,localTip.b)),expected)<.0001f, "rendered lead anchored to probe "+row);
                            Check(Cable(row,12).g < Cable(row,0).g, "gravity on meter cable "+row);
                        }
                        var meterAnim = T("Meter").GetComponent<Animator>();
                        Check(meterAnim && (meterAnim.GetCurrentAnimatorStateInfo(1).IsName("OnHold") || meterAnim.GetCurrentAnimatorStateInfo(1).IsName("On")), "meter pure-animator power ON");
                        DoUseUp("Meter"); DoDrop("Meter");
                        var m1Mpb = new MaterialPropertyBlock();
                        T("Meter/Part1").GetComponent<Renderer>().GetPropertyBlock(m1Mpb);
                        Check(m1Mpb.GetColor("_EmissionColor").r > 0.5f, "meter stays ON after drop (pure animator)");
                        // Verify mirror completed sweep cleanly
                        Check(!(bool)UdonOf("Mirror button").GetProgramVariable("sweeping") && T("Bed wall mirror/Reflection").gameObject.activeInHierarchy, "mirror sweep finished visible");
                        UdonOf("Mirror button").Interact(); // close mirror back
                        Check(rig[5].position.z > 0.48f && rig[1].position.x > 0.86f, "workstation MIDI deploy");
                        // Test MIDI key click + Pianoteq _NoteMask + HandPan F4 pitch + physical TouchSensor enabled!
                        var midiComp = (Component)desk.GetProgramVariable("midiModule");
                        var midiUdon = midiComp ? midiComp.GetComponent<UdonBehaviour>() : null;
                        var triggers = midiUdon ? (Collider[])midiUdon.GetProgramVariable("keyTouchTriggers") : null;
                        Check(triggers != null && triggers.Length == 25 && triggers[17].enabled, "midi 25 physical touch triggers enabled");
                        ClickDesk(10 + 17); // F4 (pitch == 1.0)
                        ClickDesk(10 + 12); // C4 (polyphonic second key)
                        var voices = midiUdon ? (AudioSource[])midiUdon.GetProgramVariable("voices") : null;
                        Check(voices[0].isPlaying && Mathf.Abs(voices[0].pitch - 1f) < 0.01f, "midi F4 voice pitch=1");
                        Check(voices[1].isPlaying && voices[1].pitch < 0.8f, "midi C4 polyphonic voice");
                        var nm = ((Renderer)desk.GetProgramVariable("display")).material.GetVector("_NoteMask");
                        Check((((int)nm.x & (1 << 12)) != 0) && (((int)nm.y & (1 << 1)) != 0) && nm.z > 0.5f, $"pianoteq polyphonic mask+vu nm={nm}");
                        // Verify TouchSensor physical collision rig on key 17 (Ignore Raycast trigger + kinematic RB + Udon)
                        var tsGo = triggers[17].gameObject;
                        var tsUdon = tsGo.GetComponent<UdonBehaviour>();
                        Check(tsGo.layer == 2 && triggers[17].isTrigger && tsGo.GetComponent<Rigidbody>().isKinematic && tsUdon && tsUdon.IsInitialized, "midi physical TouchSensor rig");
                        ClickDesk(4);
                        next += 2.5f;
                        break;
                    }
                    case 12:
                    {
                        Check(rig[3].position.z > 0.45f && rig[5].position.z < 0.2f, "workstation tablet deploy");
                        ClickDesk(5);
                        next += 2.5f;
                        break;
                    }
                    case 13:
                    {
                        Check(rig[4].position.z > 0.45f && rig[3].position.z < 0.25f, "workstation trackball deploy");
                        ClickDesk(5);
                        next += 1.2f;
                        break;
                    }
                    case 14:
                    {
                        Check(Vector3.Distance(rig[1].position, new Vector3(0.735f, 0.733f, 0.523f)) < 0.003f, "workstation mouse home");
                        // Articulated tools + Tweezers + Meter + Tracker + PhoneBoom + Marker
                        foreach (string k in new[] { "Tracker", "Swatch", "Crimper", "Stripper", "Scissors", "Tweezers", "Melon", "Dragon", "Pins", "Meter" })
                        {
                            DoPickup(k); DoUseDown(k);
                        }
                        // PhoneStand double-parallelogram IK
                        var phoneU = UdonOf("Phone grip");
                        phoneU.OnPickup();
                        Check((Transform)phoneU.GetProgramVariable("lowerSpringPivot") && (Transform)phoneU.GetProgramVariable("upperSpringPivot"), "phone springs");
                        T("Phone grip").position += new Vector3(.16f,-.08f,.08f);
                        B("Vinsetto Headrest").OnPickup();
                        B("Vinsetto Headrest").OnPickupUseDown();
                        DoPickup("DeathAdder Pivot");
                        T("DeathAdder Pivot").position += new Vector3(.02f,.17f,.15f);


                        // Marker Cap Posted + LidInk Menu
                        var coralPen = T("GN7100_Coral/Pen");
                        if (!coralPen) coralPen = T("GN7100 Coral/Pen");
                        if (coralPen)
                        {
                            var capU = coralPen.GetComponents<UdonBehaviour>().FirstOrDefault(u => u.TryGetProgramVariable("capAnimator", out var _));
                            Check(capU != null, "marker cap udon");
                            capU.OnPickup();
                            var ca = (Animator)capU.GetProgramVariable("capAnimator");
                            var mu = (GameObject)capU.GetProgramVariable("menu");
                            Check(ca.GetBool("Posted"), "marker cap posted");
                            Check(mu.activeSelf, "marker lid menu visible");
                            capU.OnDrop();
                            Check(!ca.GetBool("Posted"), "marker cap unposted");
                        }

                        // Throwable drop (Cushion + Pouch!)
                        B("Cushion").OnPickup(); B("Cushion").OnDrop();
                        Check(!T("Cushion").GetComponent<Rigidbody>().isKinematic, "throwable non-kinematic");
                        B("Pouch").OnPickup(); B("Pouch").OnDrop();
                        Check(!T("Pouch").GetComponent<Rigidbody>().isKinematic, "pouch throwable non-kinematic");
                        next = Time.time + 0.5f;
                        break;
                    }
                    case 15:
                    {
                        var phoneU = UdonOf("Phone grip");
                        foreach (string link in new[]{"lower","upper"})
                        {
                            var frame=(Transform)phoneU.GetProgramVariable(link+"SpringPivot");
                            var tip=(Transform)phoneU.GetProgramVariable(link+"SpringTip");
                            float length=(float)phoneU.GetProgramVariable(link+"SpringRestLen");
                            Check(Vector3.Distance(frame.TransformPoint(Vector3.forward*length),tip.position)<.002f,"phone spring follows "+link);
                        }
                        var pElbow = (Transform)phoneU.GetProgramVariable("elbow");
                        var pHinge = (Transform)phoneU.GetProgramVariable("headHinge");
                        Check(Vector3.Dot(-pElbow.forward, Vector3.up) > .999f && Vector3.Dot(-pHinge.forward, Vector3.up) > .999f, "phone parallelogram upright");
                        Check(Mathf.Abs(T("Melon/Part10").localPosition.z + .02203f)<.0001f &&
                            Mathf.Abs(T("Melon/Part20").localPosition.x - .01482f)<.0001f &&
                            Mathf.Abs(T("Melon/Part20").localPosition.z + .01508f)<.0001f,"melon layers stay aligned");
                        phoneU.OnDrop();
                        var pHead = (Transform)phoneU.GetProgramVariable("head");
                        Check(Vector3.Distance(T("Phone grip").position, pHead.position) < .002f, "phone grip snapped to head on drop");
                        var mouseTip = Cable(1,23);
                        Check(mouseTip.a > .99f && mouseTip.g > .85f && Cable(1,11).g >= .73f, "mouse follows socket");
                        CheckPlug(1,T("Anchor DeathAdder"));
                        DoDrop("DeathAdder Pivot");
                        var cloth = (RenderTexture)B("Vinsetto Headrest").GetProgramVariable("motion");
                        var old = RenderTexture.active;
                        var data = new Texture2D(81,51,TextureFormat.RGBAFloat,false,true);
                        RenderTexture.active = cloth;
                        data.ReadPixels(new Rect(0,0,81,51),0,0);
                        RenderTexture.active = old;
                        Color hem = data.GetPixel(40,49);
                        Color seam = data.GetPixel(40,1);
                        Debug.Log($"[LangleyUnifiedSmoke] hem {hem:F6} seam {seam:F6}");
                        UnityEngine.Object.DestroyImmediate(data);
                        Check(new Vector2(hem.r,hem.g).magnitude > .001f && Mathf.Abs(seam.r)+Mathf.Abs(seam.g)<.0001f,"free hem and pinned seam");
                        B("Vinsetto Headrest").OnPickupUseUp();
                        B("Vinsetto Headrest").OnDrop();
                        foreach (string k in new[] { "Swatch", "Crimper", "Stripper", "Scissors", "Melon" })
                        {
                            if (k == "Melon") Check(T(k).GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Chomp"),"melon bite active");
                            else Check(Quaternion.Angle(T(k + "/Part10").localRotation, Quaternion.identity) > 0.2f, k + " part10 motion");
                            DoUseUp(k);
                        }
                        // Meter second press toggles OFF cleanly!
                        DoUseUp("Meter"); DoDrop("Meter");
                        var mScr = T("Meter/Part1").GetComponent<Renderer>();
                        var mMpb = new MaterialPropertyBlock();
                        if (mScr) mScr.GetPropertyBlock(mMpb);
                        float mEm = mScr ? mMpb.GetColor("_EmissionColor").r : 99f;
                        Check(mScr && mScr.gameObject.activeSelf && mEm < 0.1f, $"meter toggled OFF cleanly on second press em={mEm:F2}");
                        // Tweezers motion check!
                        var twAnim = T("Tweezers").GetComponent<Animator>();
                        Check(twAnim != null && twAnim.GetFloat("Analog") > 0.5f, "tweezers analog=" + (twAnim ? twAnim.GetFloat("Analog") : -1f));
                        DoUseUp("Tweezers");

                        Check(T("Dragon/Part10").localPosition.y < -0.002f, "dragon clicker down");
                        DoDrop("Dragon"); DoDrop("Tracker");
                        break;
                    }
                    case 16:
                    {
                        Check(!T("Tracker/Part10").gameObject.activeSelf, "tracker led off after double blink");
                        Check(Quaternion.Angle(T("Crimper/Part10").localRotation, Quaternion.identity) > 1f, "crimper ratchet lock");
                        Check(T("Dragon/Part10").localPosition.sqrMagnitude < 0.000001f, "dragon clicker release");
                        DoUseDown("Crimper");
                        next += 0.55f;
                        break;
                    }
                    case 17:
                    {
                        Check(Cable(1,23).a == 0f, "mouse returns to rest");
                        Check(T("Melon").GetComponent<Animator>().GetCurrentAnimatorStateInfo(0).IsName("Rest"),"melon release");
                        DoUseUp("Crimper");
                        next += 2.7f;
                        break;
                    }
                    case 18:
                    {
                        Check(!T("Pins/Part10").gameObject.activeSelf, "pins dropped pin");
                        Check(Quaternion.Angle(T("Crimper/Part10").localRotation, Quaternion.identity) < 0.15f, "crimper ratchet full release");
                        var ikea = T("Ikea").GetComponent<BoxCollider>().bounds;
                        B("SquareMag").OnPickup();
                        PlaceForDrop("SquareMag", new Vector3(ikea.center.x, ikea.center.y, ikea.max.z - .012f));
                        B("SquareMag").OnDrop();
                        Check(T("SquareMag").position.z > ikea.max.z && !T("SquareMag").GetComponent<ParentConstraint>().constraintActive, "magnet released inside Ikea");
                        // Floor drop test
                        B("SquareMag").OnPickup();
                        PlaceForDrop("SquareMag", new Vector3(1.5f, 0.28f, 2.8f));
                        B("Shell").OnPickup();
                        PlaceForDrop("Shell", new Vector3(1.04f, 0.32f, 2.47f));
                        next = Time.time + 0.5f;
                        break;
                    }
                    case 19:
                    {
                        Check(Vector3.Distance(T("SquareMag").position, new Vector3(1.5f, 0.28f, 2.8f)) < 0.01f
                            && !T("SquareMag").GetComponent<ParentConstraint>().constraintActive, "square magnet free at drop point");
                        B("SquareMag").OnDrop();
                        B("Shell").OnDrop();
                        next = Time.time + 2.2f;
                        break;
                    }
                    case 20:
                    {
                        foreach (string k in new[] { "SquareMag", "Shell" })
                        {
                            var rb = T(k).GetComponent<Rigidbody>();
                            var pc = T(k).GetComponent<ParentConstraint>();
                            Debug.Log($"[LangleyUnifiedSmoke] FLOOR_DEBUG {k} pos={T(k).position:F4} kin={rb.isKinematic} v={rb.velocity.magnitude:F4} pcAct={(pc ? pc.constraintActive.ToString() : "none")}");
                            Check(T(k).position.y > -0.02f && T(k).position.y < 0.10f && rb.velocity.magnitude < 0.08f, $"floor rest {k} y={T(k).position.y:F4} v={rb.velocity.magnitude:F4}");
                        }
                        var behaviours = UnityEngine.Object.FindObjectsOfType<UdonBehaviour>();
                        var uninit = behaviours.Where(b => b.enabled && !b.IsInitialized).Select(b => b.name).ToArray();
                        Debug.Log($"[LangleyUnifiedSmoke] UDON_INIT active={behaviours.Length} uninit={uninit.Length} [{string.Join(",", uninit)}]");
                        Check(uninit.Length == 0, "uninitialized udons: " + string.Join(",", uninit));
                        Debug.Log("[LangleyUnifiedSmoke] ALL_21_PLAY_SMOKE_TESTS_PASSED!");
                        EditorApplication.update -= Exercise;
                        EditorApplication.Exit(0);
                        break;
                    }
                }
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.update -= Exercise;
                EditorApplication.Exit(1);
            }
        }
    }
}
