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
        private const string ScenePath = "Assets/LangleyUnified/LangleyRoom_Unified.unity";
        private static int step;
        private static float next;
        private static double limit;

        public static void RunPlaySmoke()
        {
            if (!Application.isBatchMode) throw new Exception("Batch only");
            // Fix Crimper_Unified Latched -> Releasing directly on release (Analog < 0.25), matching real SN-58B ratcheting crimper!
            var crimperCtrl = AssetDatabase.LoadAssetAtPath<UnityEditor.Animations.AnimatorController>("Assets/LangleyUnified/Items/27_Crimper/Crimper_Unified.controller");
            if (crimperCtrl && crimperCtrl.layers.Length > 0)
            {
                var sm = crimperCtrl.layers[0].stateMachine;
                UnityEditor.Animations.AnimatorState stLatched = null, stRelease = null, stReady = null;
                foreach (var cs in sm.states)
                {
                    if (cs.state.name == "Latched") stLatched = cs.state;
                    else if (cs.state.name == "Releasing") stRelease = cs.state;
                    else if (cs.state.name == "LatchedReady") stReady = cs.state;
                }
                if (stLatched != null && stRelease != null && stReady != null)
                {
                    foreach (var tr in stLatched.transitions.ToArray()) stLatched.RemoveTransition(tr);
                    var tRel = stLatched.AddTransition(stRelease);
                    tRel.hasExitTime = false;
                    tRel.duration = 0.02f;
                    tRel.AddCondition(UnityEditor.Animations.AnimatorConditionMode.Less, 0.25f, "Analog");
                    sm.RemoveState(stReady);
                    EditorUtility.SetDirty(crimperCtrl);
                    AssetDatabase.SaveAssets();
                    Debug.Log("[LangleyUnifiedSmoke] Updated Crimper_Unified Latched -> Releasing on release.");
                }
            }

            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // Render final post-reorganization verification shots (SewingDesk floor + RouterGreenLED + Day overview)
            RenderFinalChecks();
            SessionState.SetBool(TestKey, true);
            EditorApplication.isPlaying = true;
        }

        private static void RenderFinalChecks()
        {
            string outFull = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", "../.work/unity_pipeline/final_checks"));
            System.IO.Directory.CreateDirectory(outFull);
            Shader.SetGlobalFloat("_UdonLangleyNight", 0f);
            Shot(System.IO.Path.Combine(outFull, "final_01_overview_day.png"), new Vector3(2.85f, 1.55f, 3.30f), new Vector3(0.95f, 0.72f, 1.05f), 58f);
            Shot(System.IO.Path.Combine(outFull, "final_02_sewing_floor.png"), new Vector3(1.05f, 0.72f, 2.98f), new Vector3(0.32f, 0.18f, 2.48f), 48f);
            Debug.Log("[LangleyUnifiedSmoke] FINAL_SHOTS_SAVED");
        }

        private static void Shot(string path, Vector3 pos, Vector3 target, float fov)
        {
            var go = new GameObject("_FinalShotCam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos; cam.transform.LookAt(target);
            cam.fieldOfView = fov; cam.nearClipPlane = 0.03f; cam.farClipPlane = 30f;
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); tex.Apply();
            System.IO.File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = null; cam.targetTexture = null;
            UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(go);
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
                        Check(T("Unfold").gameObject.activeSelf && !T("Portable").gameObject.activeSelf, "dell unfold debian");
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
                        var brMat = T("Brother/Part21").GetComponent<Renderer>().material;
                        bool brLit = (brMat.HasProperty("_EmissionColor") && brMat.GetColor("_EmissionColor").b > 0.4f)
                                  || (brMat.HasProperty("_On") && brMat.GetFloat("_On") > 0.5f);
                        Check(brLit, "brother lcd");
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
                        // FlexLead cable
                        B("Gamepad").OnPickup(); T("Gamepad").position += Vector3.up * 0.25f;
                        break;
                    }
                    case 10:
                    {
                        Check(T("Cable_手柄/Part0").GetComponent<Renderer>().sharedMaterial.GetVector("_Delta").y > 0.23f, "flexlead stretch");
                        B("Gamepad").OnDrop();
                        B("Brother/Machine power").Interact();
                        Check(!T("Gemini/Gemini RGB").GetComponent<Camera>().enabled && !T("Gemini/Gemini Depth").GetComponent<Camera>().enabled, "gemini rgb+depth off");
                        // Test Music Player (Page 3): World-Space UI active + draggable Slider seek + Play/Pause!
                        ClickDesk(3);
                        var musSrc = (AudioSource)desk.GetProgramVariable("musicSource");
                        var musUi = (GameObject)desk.GetProgramVariable("musicUI");
                        Check(musUi && musUi.activeInHierarchy && musSrc && musSrc.isPlaying, "music player UI active + Rimmas playing");
                        var musSlider = musUi.GetComponentInChildren<UnityEngine.UI.Slider>(true);
                        var musUdon = musUi.GetComponent<UdonBehaviour>();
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
                        ClickDesk(6);
                        Check(!musSrc.isPlaying && !musUi.activeInHierarchy, "music stops & UI hides on MIDI switch");
                        next += 1.5f;
                        break;
                    }
                    case 11:
                    {
                        Check(!(bool)B("Brother/Machine power").GetProgramVariable("queued"), "sewing motor off");
                        Check(T("Cable_手柄/Part0").GetComponent<Renderer>().sharedMaterial.GetVector("_Delta").magnitude < 0.001f, "flexlead return");
                        Check(T("Meter/Part10").localPosition.magnitude > 0.05f, "meter probe swing");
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
                        var triggers = (Collider[])desk.GetProgramVariable("keyTouchTriggers");
                        Check(triggers != null && triggers.Length == 25 && triggers[17].enabled, "midi 25 physical touch triggers enabled");
                        ClickDesk(10 + 17); // F4 (pitch == 1.0)
                        ClickDesk(10 + 12); // C4 (polyphonic second key)
                        var voices = (AudioSource[])desk.GetProgramVariable("voices");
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
                        // PhoneStand IK
                        var phoneU = UdonOf("Phone grip");
                        phoneU.OnPickup();
                        Check(((AimConstraint)phoneU.GetProgramVariable("swivelAim")).constraintActive, "phone boom swivel active");
                        phoneU.OnDrop();
                        Check(!((AimConstraint)phoneU.GetProgramVariable("swivelAim")).constraintActive, "phone boom swivel inactive on drop");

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
                        foreach (string k in new[] { "Swatch", "Crimper", "Stripper", "Scissors", "Melon" })
                        {
                            Check(Quaternion.Angle(T(k + "/Part10").localRotation, Quaternion.identity) > 0.2f, k + " part10 motion");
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
                        DoUseUp("Crimper");
                        next += 2.7f;
                        break;
                    }
                    case 18:
                    {
                        Check(!T("Pins/Part10").gameObject.activeSelf, "pins dropped pin");
                        Check(Quaternion.Angle(T("Crimper/Part10").localRotation, Quaternion.identity) < 0.15f, "crimper ratchet full release");
                        // Floor drop test
                        B("SquareMag").OnPickup();
                        T("SquareMag").SetPositionAndRotation(new Vector3(1.5f, 0.28f, 2.8f), Quaternion.identity);
                        B("Shell").OnPickup();
                        T("Shell").SetPositionAndRotation(new Vector3(1.04f, 0.32f, 2.47f), Quaternion.identity);
                        next = Time.time + 0.5f;
                        break;
                    }
                    case 19:
                    {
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
                        var rtCnt = UnityEngine.Object.FindObjectsOfType<Langley.RoomTool>(true).Length;
                        Debug.Log($"[LangleyUnifiedSmoke] UDON_INIT active={behaviours.Length} uninit={uninit.Length} roomTool={rtCnt} [{string.Join(",", uninit)}]");
                        Check(uninit.Length == 0, "uninitialized udons: " + string.Join(",", uninit));
                        Check(rtCnt == 0, "legacy RoomTool still present: " + rtCnt);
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
