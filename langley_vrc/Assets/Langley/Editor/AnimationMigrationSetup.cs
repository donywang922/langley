using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Animations;
using Object = UnityEngine.Object;

namespace Langley.Editor
{
    public static class AnimationMigrationSetup
    {
        private const string Root = "Assets/Langley";
        private const string ScenePath = Root + "/LangleyRoom.unity";
        private const string AnimDir = Root + "/Animations";
        private const string PrismPrefabPath = Root + "/Prism.prefab";

        [MenuItem("Langley/Migrate All Udon Animations to Animator & Constraints")]
        public static void ApplyAll()
        {
            EnsureDir(AnimDir);
            CompileAllUdon();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

            SetupLightSwitch();
            SetupMarkers();
            SetupEquipment();
            SetupWorkstation();
            SetupRoomTools();
            SetupPhoneStand();
            SetupWindow();
            SetupWallMirror();
            SetupOfficeChair();
            SetupPrism(scene);

            // Re-sync all UdonSharpBehaviour proxies in scene
            foreach (var proxy in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
            {
                UdonSharpEditorUtility.CopyProxyToUdon(proxy);
                EditorUtility.SetDirty(proxy);
                var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(proxy);
                if (backing) EditorUtility.SetDirty(backing);
            }

            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new InvalidOperationException("Failed to save LangleyRoom.unity");
            AssetDatabase.SaveAssets();
            Debug.Log("LANGLEY ANIMATION MIGRATION COMPLETE");
        }

        private static void CompileAllUdon()
        {
            AssetDatabase.Refresh();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
        }

        private static void EnsureDir(string assetPath)
        {
            if (AssetDatabase.IsValidFolder(assetPath)) return;
            var parent = Path.GetDirectoryName(assetPath).Replace('\\', '/');
            var folder = Path.GetFileName(assetPath);
            EnsureDir(parent);
            AssetDatabase.CreateFolder(parent, folder);
        }

        private static AnimationClip CreateClip(string name, bool loop = false)
        {
            string path = $"{AnimDir}/{name}.anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing) AssetDatabase.DeleteAsset(path);
            var clip = new AnimationClip { name = name };
            if (loop)
            {
                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);
                clip.wrapMode = WrapMode.Loop;
            }
            AssetDatabase.CreateAsset(clip, path);
            return clip;
        }

        private static AnimatorController CreateController(string name)
        {
            string path = $"{AnimDir}/{name}.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(path))
                AssetDatabase.DeleteAsset(path);
            return AnimatorController.CreateAnimatorControllerAtPath(path);
        }

        private static T EnsureComp<T>(Component target) where T : Component
        {
            var c = target.GetComponent<T>();
            return c ? c : target.gameObject.AddComponent<T>();
        }

        private static Animator EnsureAnimator(GameObject go, RuntimeAnimatorController controller)
        {
            var anim = go.GetComponent<Animator>();
            if (!anim) anim = go.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.applyRootMotion = false;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            EditorUtility.SetDirty(anim);
            return anim;
        }

        private static Transform EnsureChild(Transform parent, string name)
        {
            var t = parent.Find(name);
            if (!t)
            {
                t = new GameObject(name).transform;
                t.SetParent(parent, false);
            }
            return t;
        }

        private static void SetCurve(AnimationClip clip, string path, Type type, string prop, AnimationCurve curve, bool linear = true)
        {
            if (linear)
            {
                for (int i = 0; i < curve.length; i++)
                {
                    AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                    AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.Linear);
                }
            }
            clip.SetCurve(path, type, prop, curve);
        }

        private static AnimationCurve ConstCurve(float value, float duration = 0.0166667f)
        {
            return new AnimationCurve(new Keyframe(0f, value), new Keyframe(duration, value));
        }

        private static void SetPosConst(AnimationClip clip, string path, Vector3 pos, float dur = 0.0166667f)
        {
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.x", ConstCurve(pos.x, dur));
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.y", ConstCurve(pos.y, dur));
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.z", ConstCurve(pos.z, dur));
        }

        private static void SetEulerConst(AnimationClip clip, string path, Vector3 euler, float dur = 0.0166667f)
        {
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.x", ConstCurve(euler.x, dur));
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.y", ConstCurve(euler.y, dur));
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.z", ConstCurve(euler.z, dur));
        }

        private static void SetSampledPos(AnimationClip clip, string path, float duration, int samples, Func<float, Vector3> fn)
        {
            var cx = new AnimationCurve();
            var cy = new AnimationCurve();
            var cz = new AnimationCurve();
            for (int i = 0; i <= samples; i++)
            {
                float u = (float)i / samples;
                float t = u * duration;
                Vector3 v = fn(u);
                cx.AddKey(t, v.x);
                cy.AddKey(t, v.y);
                cz.AddKey(t, v.z);
            }
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.x", cx);
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.y", cy);
            SetCurve(clip, path, typeof(Transform), "m_LocalPosition.z", cz);
        }

        private static void SetSampledEuler(AnimationClip clip, string path, float duration, int samples, Func<float, Vector3> fn)
        {
            var cx = new AnimationCurve();
            var cy = new AnimationCurve();
            var cz = new AnimationCurve();
            for (int i = 0; i <= samples; i++)
            {
                float u = (float)i / samples;
                float t = u * duration;
                Vector3 v = fn(u);
                cx.AddKey(t, v.x);
                cy.AddKey(t, v.y);
                cz.AddKey(t, v.z);
            }
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.x", cx);
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.y", cy);
            SetCurve(clip, path, typeof(Transform), "localEulerAnglesRaw.z", cz);
        }

        private static void SetSampledFloat(AnimationClip clip, string path, Type type, string prop, float duration, int samples, Func<float, float> fn)
        {
            var c = new AnimationCurve();
            for (int i = 0; i <= samples; i++)
            {
                float u = (float)i / samples;
                c.AddKey(u * duration, fn(u));
            }
            SetCurve(clip, path, type, prop, c);
        }

        private static AnimatorState AddState(AnimatorStateMachine sm, string name, Motion motion)
        {
            var s = sm.AddState(name);
            s.motion = motion;
            s.writeDefaultValues = false;
            return s;
        }

        private static AnimatorStateTransition AddTrans(AnimatorState from, AnimatorState to, float dur, bool hasExit = false, float exitTime = 1f)
        {
            var tr = from.AddTransition(to);
            tr.hasExitTime = hasExit;
            tr.exitTime = exitTime;
            tr.hasFixedDuration = true;
            tr.duration = dur;
            return tr;
        }

        private static void SetupParentConstraint(ParentConstraint c, (Transform target, float weight, Vector3 posOff, Vector3 rotOff)[] sources, bool active)
        {
            c.constraintActive = false;
            c.locked = false;
            while (c.sourceCount > 0) c.RemoveSource(0);
            for (int i = 0; i < sources.Length; i++)
            {
                c.AddSource(new ConstraintSource { sourceTransform = sources[i].target, weight = sources[i].weight });
                c.SetTranslationOffset(i, sources[i].posOff);
                c.SetRotationOffset(i, sources[i].rotOff);
            }
            c.translationAxis = Axis.X | Axis.Y | Axis.Z;
            c.rotationAxis = Axis.X | Axis.Y | Axis.Z;
            c.weight = 1f;
            c.locked = true;
            c.constraintActive = active;
            EditorUtility.SetDirty(c);
        }

        private static void SetupPositionConstraint(PositionConstraint c, (Transform target, float weight)[] sources, Vector3 offset, Axis axes, bool active)
        {
            c.constraintActive = false;
            c.locked = false;
            while (c.sourceCount > 0) c.RemoveSource(0);
            foreach (var s in sources)
                c.AddSource(new ConstraintSource { sourceTransform = s.target, weight = s.weight });
            c.translationOffset = offset;
            c.translationAxis = axes;
            c.weight = 1f;
            c.locked = true;
            c.constraintActive = active;
            EditorUtility.SetDirty(c);
        }

        private static void SetupRotationConstraint(RotationConstraint c, Transform target, Vector3 offset, Axis axes, bool active)
        {
            c.constraintActive = false;
            c.locked = false;
            while (c.sourceCount > 0) c.RemoveSource(0);
            c.AddSource(new ConstraintSource { sourceTransform = target, weight = 1f });
            c.rotationOffset = offset;
            c.rotationAxis = axes;
            c.weight = 1f;
            c.locked = true;
            c.constraintActive = active;
            EditorUtility.SetDirty(c);
        }

        private static void SetupAimConstraint(AimConstraint c, Transform target, Vector3 aimVec, Vector3 upVec,
            AimConstraint.WorldUpType upType, Transform upObj, Vector3 upWorldVec, Vector3 rotOffset, Axis axes, bool active)
        {
            c.constraintActive = false;
            c.locked = false;
            while (c.sourceCount > 0) c.RemoveSource(0);
            c.AddSource(new ConstraintSource { sourceTransform = target, weight = 1f });
            c.aimVector = aimVec;
            c.upVector = upVec;
            c.worldUpType = upType;
            c.worldUpObject = upObj;
            c.worldUpVector = upWorldVec;
            c.rotationOffset = rotOffset;
            c.rotationAxis = axes;
            c.weight = 1f;
            c.locked = true;
            c.constraintActive = active;
            EditorUtility.SetDirty(c);
        }

        // ---------------------------------------------------------------------
        // 1. RoomLightSwitch
        // ---------------------------------------------------------------------
        private static void SetupLightSwitch()
        {
            var sw = Object.FindObjectOfType<RoomLightSwitch>(true);
            if (!sw || !sw.rocker) throw new Exception("Missing RoomLightSwitch");
            var ctrl = CreateController("SwitchRocker");
            ctrl.AddParameter("Off", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;

            var cOn = CreateClip("SwitchRocker_On");
            SetEulerConst(cOn, "", new Vector3(8f, 0f, 0f));
            var cOff = CreateClip("SwitchRocker_Off");
            SetEulerConst(cOff, "", new Vector3(-8f, 0f, 0f));

            var sOn = AddState(sm, "On", cOn);
            var sOff = AddState(sm, "Off", cOff);
            sm.defaultState = sOn;
            AddTrans(sOn, sOff, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Off");
            AddTrans(sOff, sOn, 0.04f).AddCondition(AnimatorConditionMode.IfNot, 0, "Off");

            sw.rockerAnimator = EnsureAnimator(sw.rocker.gameObject, ctrl);
            PrefabUtility.RecordPrefabInstancePropertyModifications(sw.rocker.gameObject);
            Debug.Log("Migrated RoomLightSwitch -> SwitchRocker.controller");
        }

        // ---------------------------------------------------------------------
        // 2. MarkerPresentation (9 markers sharing 1 controller)
        // ---------------------------------------------------------------------
        private static void SetupMarkers()
        {
            var markers = Object.FindObjectsOfType<MarkerPresentation>(true);
            if (markers.Length == 0) throw new Exception("Missing MarkerPresentation");

            var ctrl = CreateController("MarkerCap");
            ctrl.AddParameter("Posted", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;

            var cCap = CreateClip("MarkerCap_Capped");
            SetPosConst(cCap, "", Vector3.zero);
            SetEulerConst(cCap, "", Vector3.zero);

            var cPost = CreateClip("MarkerCap_Posted");
            SetPosConst(cPost, "", new Vector3(0f, 0f, -0.0362f));
            SetEulerConst(cPost, "", new Vector3(180f, 0f, 0f));

            var sCap = AddState(sm, "Capped", cCap);
            var sPost = AddState(sm, "Posted", cPost);
            sm.defaultState = sCap;
            AddTrans(sCap, sPost, 0f).AddCondition(AnimatorConditionMode.If, 0, "Posted");
            AddTrans(sPost, sCap, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Posted");

            foreach (var m in markers)
                m.capAnimator = EnsureAnimator(m.cap.gameObject, ctrl);

            Debug.Log($"Migrated {markers.Length} MarkerPresentations -> MarkerCap.controller");
        }

        // ---------------------------------------------------------------------
        // 3. Equipment (Mode 0 Portable, Mode 1 Notebook, Mode 2 Sewing Machine)
        // ---------------------------------------------------------------------
        private static void SetupEquipment()
        {
            var equips = Object.FindObjectsOfType<Equipment>(true);
            float dur = 1f / 1.35f;

            // Mode 0: Dell Portable Display + CompactKeys + TravelMouse
            var e0 = equips.Single(e => e.mode == 0);
            var targetA = EnsureChild(e0.transform, "CompactKeysTarget");
            var targetB = EnsureChild(e0.transform, "TravelMouseTarget");
            var pcA = EnsureComp<PositionConstraint>(e0.part);
            var pcB = EnsureComp<PositionConstraint>(e0.other);
            pcA.constraintActive = false;
            pcB.constraintActive = false;

            Vector3 startAWorld = e0.part.position;
            Vector3 startBWorld = e0.other.position;
            Vector3 endAWorld = new Vector3(.447f, .003f, 1.719f);
            Vector3 endBWorld = new Vector3(.445f, .003f, 1.409f);
            Vector3 startALocal = e0.transform.InverseTransformPoint(startAWorld);
            Vector3 startBLocal = e0.transform.InverseTransformPoint(startBWorld);
            Vector3 endALocal = e0.transform.InverseTransformPoint(endAWorld);
            Vector3 endBLocal = e0.transform.InverseTransformPoint(endBWorld);
            Vector3 upLocal = e0.transform.InverseTransformDirection(Vector3.up);
            targetA.localPosition = startALocal;
            targetB.localPosition = startBLocal;

            SetupPositionConstraint(pcA, new[] { (targetA, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);
            SetupPositionConstraint(pcB, new[] { (targetB, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

            var ctrl0 = CreateController("PortableDisplay");
            ctrl0.AddParameter("Open", AnimatorControllerParameterType.Bool);
            var sm0 = ctrl0.layers[0].stateMachine;

            Vector3 EvalArc(Vector3 a, Vector3 b, float u)
            {
                float f = Mathf.SmoothStep(0f, 1f, u);
                float slide = Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, f * 1.4f));
                return Vector3.Lerp(a, b, slide) + upLocal * (Mathf.Sin(Mathf.PI * slide) * .097f);
            }

            var pClosed = CreateClip("Portable_Closed");
            SetPosConst(pClosed, "CompactKeysTarget", startALocal);
            SetPosConst(pClosed, "TravelMouseTarget", startBLocal);

            var pOpen = CreateClip("Portable_Open");
            SetPosConst(pOpen, "CompactKeysTarget", endALocal);
            SetPosConst(pOpen, "TravelMouseTarget", endBLocal);

            var pOpening = CreateClip("Portable_Opening");
            SetSampledPos(pOpening, "CompactKeysTarget", dur, 45, u => EvalArc(startALocal, endALocal, u));
            SetSampledPos(pOpening, "TravelMouseTarget", dur, 45, u => EvalArc(startBLocal, endBLocal, u));

            var pClosing = CreateClip("Portable_Closing");
            SetSampledPos(pClosing, "CompactKeysTarget", dur, 45, u => EvalArc(startALocal, endALocal, 1f - u));
            SetSampledPos(pClosing, "TravelMouseTarget", dur, 45, u => EvalArc(startBLocal, endBLocal, 1f - u));

            var s0C = AddState(sm0, "Closed", pClosed);
            var s0Og = AddState(sm0, "Opening", pOpening);
            var s0O = AddState(sm0, "Open", pOpen);
            var s0Cg = AddState(sm0, "Closing", pClosing);
            sm0.defaultState = s0C;
            AddTrans(s0C, s0Og, 0f).AddCondition(AnimatorConditionMode.If, 0, "Open");
            AddTrans(s0Og, s0O, 0f, true, 1f);
            AddTrans(s0O, s0Cg, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Open");
            AddTrans(s0Cg, s0C, 0f, true, 1f);
            AddTrans(s0Og, s0Cg, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Open");
            AddTrans(s0Cg, s0Og, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Open");
            e0.animator = EnsureAnimator(e0.gameObject, ctrl0);

            // Mode 1: Notebook Lid
            var e1 = equips.Single(e => e.mode == 1);
            string lidPath = AnimationUtility.CalculateTransformPath(e1.part, e1.transform);
            string scrPath = AnimationUtility.CalculateTransformPath(e1.screen.transform, e1.transform);
            var ctrl1 = CreateController("NotebookLid");
            ctrl1.AddParameter("Open", AnimatorControllerParameterType.Bool);
            var sm1 = ctrl1.layers[0].stateMachine;

            var nClosed = CreateClip("Notebook_Closed");
            SetEulerConst(nClosed, lidPath, Vector3.zero);
            SetCurve(nClosed, scrPath, typeof(MeshRenderer), "material._On", ConstCurve(0f));

            var nOpen = CreateClip("Notebook_Open");
            SetEulerConst(nOpen, lidPath, new Vector3(108f, 0f, 0f));
            SetCurve(nOpen, scrPath, typeof(MeshRenderer), "material._On", ConstCurve(1f));

            var nOpening = CreateClip("Notebook_Opening");
            SetSampledEuler(nOpening, lidPath, dur, 45, u => new Vector3(108f * Mathf.SmoothStep(0f, 1f, u), 0f, 0f));
            SetSampledFloat(nOpening, scrPath, typeof(MeshRenderer), "material._On", dur, 45, u => Mathf.SmoothStep(0f, 1f, u));

            var nClosing = CreateClip("Notebook_Closing");
            SetSampledEuler(nClosing, lidPath, dur, 45, u => new Vector3(108f * Mathf.SmoothStep(0f, 1f, 1f - u), 0f, 0f));
            SetSampledFloat(nClosing, scrPath, typeof(MeshRenderer), "material._On", dur, 45, u => Mathf.SmoothStep(0f, 1f, 1f - u));

            var s1C = AddState(sm1, "Closed", nClosed);
            var s1Og = AddState(sm1, "Opening", nOpening);
            var s1O = AddState(sm1, "Open", nOpen);
            var s1Cg = AddState(sm1, "Closing", nClosing);
            sm1.defaultState = s1C;
            AddTrans(s1C, s1Og, 0f).AddCondition(AnimatorConditionMode.If, 0, "Open");
            AddTrans(s1Og, s1O, 0f, true, 1f);
            AddTrans(s1O, s1Cg, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Open");
            AddTrans(s1Cg, s1C, 0f, true, 1f);
            AddTrans(s1Og, s1Cg, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Open");
            AddTrans(s1Cg, s1Og, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Open");
            e1.animator = EnsureAnimator(e1.gameObject, ctrl1);

            // Mode 2: Brother Sewing Machine + Pedal
            var e2 = equips.Single(e => e.mode == 2);
            var brother = e2.part.parent;
            string needlePath = AnimationUtility.CalculateTransformPath(e2.part, brother);
            var ctrl2 = CreateController("SewingMachine");
            ctrl2.AddParameter("Power", AnimatorControllerParameterType.Bool);
            ctrl2.AddParameter("Running", AnimatorControllerParameterType.Bool);
            var sm2 = ctrl2.layers[0].stateMachine;

            var swIdle = CreateClip("Sewing_Idle");
            SetPosConst(swIdle, needlePath, Vector3.zero);

            float startLen = e2.onClip ? e2.onClip.length : 1.5f;
            var swStart = CreateClip("Sewing_Startup");
            int startSamples = Mathf.Max(30, Mathf.RoundToInt(startLen * 60f));
            SetSampledPos(swStart, needlePath, startLen, startSamples, u =>
            {
                float t = u * startLen;
                float stroke = Mathf.Pow(Mathf.Sin(t * 6f), 2f);
                if (u >= 0.999f) stroke = 0f;
                return Vector3.down * (.015f * stroke);
            });

            var swReady = CreateClip("Sewing_Ready");
            SetPosConst(swReady, needlePath, Vector3.zero);

            float runPeriod = 2f * Mathf.PI / 49f;
            var swRun = CreateClip("Sewing_Running", loop: true);
            SetSampledPos(swRun, needlePath, runPeriod, 32, u =>
            {
                float stroke = .5f + .5f * Mathf.Sin(u * 2f * Mathf.PI);
                return Vector3.down * (.015f * stroke);
            });

            var s2I = AddState(sm2, "Idle", swIdle);
            var s2S = AddState(sm2, "Startup", swStart);
            var s2Rd = AddState(sm2, "Ready", swReady);
            var s2Rn = AddState(sm2, "Running", swRun);
            sm2.defaultState = s2I;
            AddTrans(s2I, s2S, 0f).AddCondition(AnimatorConditionMode.If, 0, "Power");
            AddTrans(s2S, s2Rd, 0f, true, 1f);
            AddTrans(s2Rd, s2Rn, 0.03f).AddCondition(AnimatorConditionMode.If, 0, "Running");
            AddTrans(s2Rn, s2Rd, 0.03f).AddCondition(AnimatorConditionMode.IfNot, 0, "Running");
            AddTrans(s2S, s2I, 0.05f).AddCondition(AnimatorConditionMode.IfNot, 0, "Power");
            AddTrans(s2Rd, s2I, 0.05f).AddCondition(AnimatorConditionMode.IfNot, 0, "Power");
            AddTrans(s2Rn, s2I, 0.05f).AddCondition(AnimatorConditionMode.IfNot, 0, "Power");
            e2.animator = EnsureAnimator(brother.gameObject, ctrl2);

            string pedalPartPath = AnimationUtility.CalculateTransformPath(e2.other, e2.pedal);
            var ctrlPedal = CreateController("SewingPedal");
            ctrlPedal.AddParameter("Pushed", AnimatorControllerParameterType.Bool);
            var smP = ctrlPedal.layers[0].stateMachine;
            var pRel = CreateClip("Pedal_Released");
            SetEulerConst(pRel, pedalPartPath, Vector3.zero);
            var pPre = CreateClip("Pedal_Pressed");
            SetEulerConst(pPre, pedalPartPath, new Vector3(7f, 0f, 0f));
            var sPR = AddState(smP, "Released", pRel);
            var sPP = AddState(smP, "Pressed", pPre);
            smP.defaultState = sPR;
            AddTrans(sPR, sPP, 0.125f).AddCondition(AnimatorConditionMode.If, 0, "Pushed");
            AddTrans(sPP, sPR, 0.125f).AddCondition(AnimatorConditionMode.IfNot, 0, "Pushed");
            e2.pedalAnimator = EnsureAnimator(e2.pedal.gameObject, ctrlPedal);

            Debug.Log("Migrated Equipment (3 modes) -> PortableDisplay, NotebookLid, SewingMachine, SewingPedal");
        }

        // ---------------------------------------------------------------------
        // 4. Workstation (Desk Rig Animator + 3 Constraints + 25-Layer Key Animator)
        // ---------------------------------------------------------------------
        private static void SetupWorkstation()
        {
            var desk = Object.FindObjectOfType<Workstation>(true);
            if (!desk) throw new Exception("Missing Workstation");
            var root = desk.transform;

            // Disable existing constraints temporarily to read exact rest positions
            var mc = EnsureComp<ParentConstraint>(desk.rig[1]);
            var sc = EnsureComp<ParentConstraint>(desk.rig[6]);
            var bc = EnsureComp<PositionConstraint>(desk.rig[7]);
            mc.constraintActive = false;
            sc.constraintActive = false;
            bc.constraintActive = false;

            Vector3[] home = desk.rig.Select(t => t.position).ToArray();

            var mouseAnchor = EnsureChild(root, "MouseAnchor");
            mouseAnchor.SetPositionAndRotation(home[1], Quaternion.identity);
            var stylusAnchor = EnsureChild(root, "StylusAnchor");
            stylusAnchor.SetPositionAndRotation(home[6], Quaternion.identity);
            var ballAnchor = EnsureChild(desk.rig[4], "BallAnchor");
            ballAnchor.SetPositionAndRotation(home[7], Quaternion.identity);

            SetupParentConstraint(mc, new[] { (mouseAnchor, 1f, Vector3.zero, Vector3.zero) }, true);
            SetupParentConstraint(sc, new[] { (stylusAnchor, 1f, Vector3.zero, Vector3.zero) }, true);
            SetupPositionConstraint(bc, new[] { (ballAnchor, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

            desk.mouseAnchor = mouseAnchor;
            desk.stylusAnchor = stylusAnchor;
            desk.ballAnchor = ballAnchor;
            desk.mouseConstraint = mc;
            desk.stylusConstraint = sc;
            desk.ballConstraint = bc;

            string pRig0 = AnimationUtility.CalculateTransformPath(desk.rig[0], root);
            string pMouse = AnimationUtility.CalculateTransformPath(mouseAnchor, root);
            string pRig3 = AnimationUtility.CalculateTransformPath(desk.rig[3], root);
            string pRig4 = AnimationUtility.CalculateTransformPath(desk.rig[4], root);
            string pRig5 = AnimationUtility.CalculateTransformPath(desk.rig[5], root);
            string pStylus = AnimationUtility.CalculateTransformPath(stylusAnchor, root);
            string pPads = AnimationUtility.CalculateTransformPath(desk.pads.transform, root);
            string pTabHit = AnimationUtility.CalculateTransformPath(desk.tabletHit.transform, root);
            string pMidiHit = AnimationUtility.CalculateTransformPath(desk.midiHit.transform, root);
            string[] pKeyHits = desk.keyHits.Select(k => AnimationUtility.CalculateTransformPath(k.transform, root)).ToArray();

            float Ease(float x) => Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x));

            // Evaluates exact local transforms at (movingId, t, nudgePhase)
            // When movingId==0: only t in [0..1] (Home <-> Clear)
            // When movingId in {4,5,6}:
            //   nudge in [0..1] runs before pull (for 4 and 6); t in [1..4] runs pull/slide/settle
            void SampleDeskPose(int movingId, float t, float nudge,
                out Vector3 pos0, out Vector3 posM, out Vector3 pos3, out Vector3 pos4,
                out Vector3 pos5, out Vector3 rot5, out Vector3 posS)
            {
                float shift = Ease((t - .36f) * 1.57f);
                float clearance = shift * (1f - Ease(t - 3f));
                Vector3 w0 = home[0] + new Vector3(.138f * shift, 0f, .128f * clearance);
                Vector3 wM = home[1] + new Vector3(.160f * shift, 0f, .186f * clearance);

                Vector3 w3 = home[3];
                Vector3 w4 = home[4];
                Vector3 w5 = home[5];
                Vector3 e5 = Vector3.zero;

                if (movingId == 4)
                {
                    float pull = Ease(t - 1f), slide = Ease(t - 2f), settle = Ease(t - 3f);
                    w3.z = Mathf.Lerp(w3.z, .412f, pull) + .074f * settle;
                    w3.x -= .026f * Ease(nudge);
                    w3.x = Mathf.Lerp(w3.x, .678f, slide);
                    w3.y += .004f * pull - .0008f * settle;
                }
                else if (movingId == 5)
                {
                    float pull = Ease(t - 1f), slide = Ease(t - 2f), settle = Ease(t - 3f);
                    w4.z = Mathf.Lerp(w4.z, .412f, pull) + .074f * settle;
                    w4.x = Mathf.Lerp(w4.x, .678f, slide);
                    w4.y += .004f * pull - .0008f * settle;
                }
                else if (movingId == 6)
                {
                    float pull = Ease(t - 1f);
                    w5.x = Mathf.Lerp(w5.x, .682f, Ease(nudge));
                    w5.z = Mathf.Lerp(w5.z, .501f, Ease((t - 1f) * .5f));
                    w5.y += .0032f * pull;
                    e5 = new Vector3(1.07f * pull, 0f, 0f);
                }

                float front = movingId == 4 ? Ease(t - 3f) : 0f;
                Vector3 wS = home[6] + (w3 - home[3]) + new Vector3(.014f * front, .023f * Mathf.Sin(front * Mathf.PI), .190f * front);

                pos0 = root.InverseTransformPoint(w0);
                posM = root.InverseTransformPoint(wM);
                pos3 = root.InverseTransformPoint(w3);
                pos4 = root.InverseTransformPoint(w4);
                pos5 = root.InverseTransformPoint(w5);
                rot5 = e5;
                posS = root.InverseTransformPoint(wS);
            }

            void WriteAuxState(AnimationClip clip, int readyPage, float dur)
            {
                bool tabReady = readyPage == 4;
                bool pianoReady = readyPage == 6;

                SetCurve(clip, pPads, typeof(GameObject), "m_IsActive", ConstCurve(pianoReady ? 1f : 0f, dur));

                Vector3 tSize = new Vector3(.2f, .018f, tabReady ? .119f : .197f);
                Vector3 tCenter = new Vector3(0f, 0f, tabReady ? -.021f : 0f);
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Size.x", ConstCurve(tSize.x, dur));
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Size.y", ConstCurve(tSize.y, dur));
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Size.z", ConstCurve(tSize.z, dur));
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Center.x", ConstCurve(tCenter.x, dur));
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Center.y", ConstCurve(tCenter.y, dur));
                SetCurve(clip, pTabHit, typeof(BoxCollider), "m_Center.z", ConstCurve(tCenter.z, dur));

                Vector3 mSize = new Vector3(.353f, .049f, pianoReady ? .116f : .26f);
                Vector3 mCenter = new Vector3(0f, .026f, pianoReady ? -.05f : .02f);
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Size.x", ConstCurve(mSize.x, dur));
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Size.y", ConstCurve(mSize.y, dur));
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Size.z", ConstCurve(mSize.z, dur));
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Center.x", ConstCurve(mCenter.x, dur));
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Center.y", ConstCurve(mCenter.y, dur));
                SetCurve(clip, pMidiHit, typeof(BoxCollider), "m_Center.z", ConstCurve(mCenter.z, dur));

                for (int i = 0; i < pKeyHits.Length; i++)
                    SetCurve(clip, pKeyHits[i], typeof(BoxCollider), "m_Enabled", ConstCurve(pianoReady ? 1f : 0f, dur));
            }

            AnimationClip MakeDeskHoldClip(string name, int movingId, float t, float nudge, int readyPage)
            {
                var clip = CreateClip(name);
                SampleDeskPose(movingId, t, nudge, out var p0, out var pM, out var p3, out var p4, out var p5, out var r5, out var pS);
                SetPosConst(clip, pRig0, p0);
                SetPosConst(clip, pMouse, pM);
                SetPosConst(clip, pRig3, p3);
                SetPosConst(clip, pRig4, p4);
                SetPosConst(clip, pRig5, p5);
                SetEulerConst(clip, pRig5, r5);
                SetPosConst(clip, pStylus, pS);
                WriteAuxState(clip, readyPage, 0.0166667f);
                return clip;
            }

            AnimationClip MakeDeskMoveClip(string name, int movingId, float t0, float t1, float n0, float n1, float dur, int samples = 20)
            {
                var clip = CreateClip(name);
                var c0x = new AnimationCurve(); var c0y = new AnimationCurve(); var c0z = new AnimationCurve();
                var cMx = new AnimationCurve(); var cMy = new AnimationCurve(); var cMz = new AnimationCurve();
                var c3x = new AnimationCurve(); var c3y = new AnimationCurve(); var c3z = new AnimationCurve();
                var c4x = new AnimationCurve(); var c4y = new AnimationCurve(); var c4z = new AnimationCurve();
                var c5x = new AnimationCurve(); var c5y = new AnimationCurve(); var c5z = new AnimationCurve();
                var c5rx = new AnimationCurve(); var c5ry = new AnimationCurve(); var c5rz = new AnimationCurve();
                var cSx = new AnimationCurve(); var cSy = new AnimationCurve(); var cSz = new AnimationCurve();

                for (int i = 0; i <= samples; i++)
                {
                    float u = (float)i / samples;
                    float time = u * dur;
                    SampleDeskPose(movingId, Mathf.Lerp(t0, t1, u), Mathf.Lerp(n0, n1, u),
                        out var p0, out var pM, out var p3, out var p4, out var p5, out var r5, out var pS);
                    c0x.AddKey(time, p0.x); c0y.AddKey(time, p0.y); c0z.AddKey(time, p0.z);
                    cMx.AddKey(time, pM.x); cMy.AddKey(time, pM.y); cMz.AddKey(time, pM.z);
                    c3x.AddKey(time, p3.x); c3y.AddKey(time, p3.y); c3z.AddKey(time, p3.z);
                    c4x.AddKey(time, p4.x); c4y.AddKey(time, p4.y); c4z.AddKey(time, p4.z);
                    c5x.AddKey(time, p5.x); c5y.AddKey(time, p5.y); c5z.AddKey(time, p5.z);
                    c5rx.AddKey(time, r5.x); c5ry.AddKey(time, r5.y); c5rz.AddKey(time, r5.z);
                    cSx.AddKey(time, pS.x); cSy.AddKey(time, pS.y); cSz.AddKey(time, pS.z);
                }
                SetCurve(clip, pRig0, typeof(Transform), "m_LocalPosition.x", c0x);
                SetCurve(clip, pRig0, typeof(Transform), "m_LocalPosition.y", c0y);
                SetCurve(clip, pRig0, typeof(Transform), "m_LocalPosition.z", c0z);
                SetCurve(clip, pMouse, typeof(Transform), "m_LocalPosition.x", cMx);
                SetCurve(clip, pMouse, typeof(Transform), "m_LocalPosition.y", cMy);
                SetCurve(clip, pMouse, typeof(Transform), "m_LocalPosition.z", cMz);
                SetCurve(clip, pRig3, typeof(Transform), "m_LocalPosition.x", c3x);
                SetCurve(clip, pRig3, typeof(Transform), "m_LocalPosition.y", c3y);
                SetCurve(clip, pRig3, typeof(Transform), "m_LocalPosition.z", c3z);
                SetCurve(clip, pRig4, typeof(Transform), "m_LocalPosition.x", c4x);
                SetCurve(clip, pRig4, typeof(Transform), "m_LocalPosition.y", c4y);
                SetCurve(clip, pRig4, typeof(Transform), "m_LocalPosition.z", c4z);
                SetCurve(clip, pRig5, typeof(Transform), "m_LocalPosition.x", c5x);
                SetCurve(clip, pRig5, typeof(Transform), "m_LocalPosition.y", c5y);
                SetCurve(clip, pRig5, typeof(Transform), "m_LocalPosition.z", c5z);
                SetCurve(clip, pRig5, typeof(Transform), "localEulerAnglesRaw.x", c5rx);
                SetCurve(clip, pRig5, typeof(Transform), "localEulerAnglesRaw.y", c5ry);
                SetCurve(clip, pRig5, typeof(Transform), "localEulerAnglesRaw.z", c5rz);
                SetCurve(clip, pStylus, typeof(Transform), "m_LocalPosition.x", cSx);
                SetCurve(clip, pStylus, typeof(Transform), "m_LocalPosition.y", cSy);
                SetCurve(clip, pStylus, typeof(Transform), "m_LocalPosition.z", cSz);
                WriteAuxState(clip, 0, dur);
                return clip;
            }

            var rigCtrl = CreateController("WorkstationRig");
            rigCtrl.AddParameter("Target", AnimatorControllerParameterType.Int);
            var sm = rigCtrl.layers[0].stateMachine;

            float dClear = 0.18f, dNudge = 0.08f, dSeg = 0.20f;
            var sHome = AddState(sm, "Home", MakeDeskHoldClip("Desk_Home", 0, 0f, 0f, 0));
            var sHomeToClear = AddState(sm, "HomeToClear", MakeDeskMoveClip("Desk_HomeToClear", 0, 0f, 1f, 0f, 0f, dClear));
            var sClear = AddState(sm, "Clear", MakeDeskHoldClip("Desk_Clear", 0, 1f, 0f, 0));
            var sClearToHome = AddState(sm, "ClearToHome", MakeDeskMoveClip("Desk_ClearToHome", 0, 1f, 0f, 0f, 0f, dClear));
            sm.defaultState = sHome;

            AddTrans(sHome, sHomeToClear, 0f).AddCondition(AnimatorConditionMode.NotEqual, 0, "Target");
            AddTrans(sHomeToClear, sClear, 0f, true, 1f);
            AddTrans(sClear, sClearToHome, 0f).AddCondition(AnimatorConditionMode.Equals, 0, "Target");
            AddTrans(sClearToHome, sHome, 0f, true, 1f);

            // Build symmetric segmented deploy/retract branches for devices 4, 5, 6
            foreach (int id in new[] { 4, 5, 6 })
            {
                bool hasNudge = id == 4 || id == 6;
                AnimatorState sNudge = null, sUnnudge = null;
                if (hasNudge)
                {
                    sNudge = AddState(sm, $"Nudge{id}", MakeDeskMoveClip($"Desk_Nudge{id}", id, 1f, 1f, 0f, 1f, dNudge, 10));
                    sUnnudge = AddState(sm, $"Unnudge{id}", MakeDeskMoveClip($"Desk_Unnudge{id}", id, 1f, 1f, 1f, 0f, dNudge, 10));
                }
                var sPull = AddState(sm, $"Pull{id}", MakeDeskMoveClip($"Desk_Pull{id}", id, 1f, 2f, 1f, 1f, dSeg));
                var sSlide = AddState(sm, $"Slide{id}", MakeDeskMoveClip($"Desk_Slide{id}", id, 2f, 3f, 1f, 1f, dSeg));
                var sSettle = AddState(sm, $"Settle{id}", MakeDeskMoveClip($"Desk_Settle{id}", id, 3f, 4f, 1f, 1f, dSeg));
                var sReady = AddState(sm, $"Ready{id}", MakeDeskHoldClip($"Desk_Ready{id}", id, 4f, 1f, id));
                var sRetSettle = AddState(sm, $"RetSettle{id}", MakeDeskMoveClip($"Desk_RetSettle{id}", id, 4f, 3f, 1f, 1f, dSeg));
                var sRetSlide = AddState(sm, $"RetSlide{id}", MakeDeskMoveClip($"Desk_RetSlide{id}", id, 3f, 2f, 1f, 1f, dSeg));
                var sRetPull = AddState(sm, $"RetPull{id}", MakeDeskMoveClip($"Desk_RetPull{id}", id, 2f, 1f, 1f, 1f, dSeg));

                // Forward chain (each segment checks Target == id to continue, else reverses cleanly!)
                if (hasNudge)
                {
                    AddTrans(sClear, sNudge, 0f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                    AddTrans(sNudge, sPull, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                    AddTrans(sNudge, sUnnudge, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                }
                else
                {
                    AddTrans(sClear, sPull, 0f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                }

                AddTrans(sPull, sSlide, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                AddTrans(sPull, sRetPull, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");

                AddTrans(sSlide, sSettle, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                AddTrans(sSlide, sRetSlide, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");

                AddTrans(sSettle, sReady, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                AddTrans(sSettle, sRetSettle, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");

                // Reverse chain
                AddTrans(sReady, sRetSettle, 0f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                AddTrans(sRetSettle, sRetSlide, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                AddTrans(sRetSettle, sSettle, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");

                AddTrans(sRetSlide, sRetPull, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                AddTrans(sRetSlide, sSlide, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");

                if (hasNudge)
                {
                    AddTrans(sRetPull, sUnnudge, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                    AddTrans(sRetPull, sPull, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                    AddTrans(sUnnudge, sClear, 0f, true, 1f);
                }
                else
                {
                    AddTrans(sRetPull, sClear, 0f, true, 1f).AddCondition(AnimatorConditionMode.NotEqual, id, "Target");
                    AddTrans(sRetPull, sPull, 0f, true, 1f).AddCondition(AnimatorConditionMode.Equals, id, "Target");
                }
            }

            desk.rigAnimator = EnsureAnimator(root.gameObject, rigCtrl);

            // 25-Layer MIDI Piano Key Animator on MiniLab (desk.parts[5])
            var miniLab = desk.parts[5];
            var keyCtrl = CreateController("MiniLabKeys");
            // Remove auto-created layer 0 and rebuild 25 clean layers
            var layers = new AnimatorControllerLayer[25];
            for (int i = 0; i < 25; i++)
            {
                var key = desk.keys[i];
                string kPath = AnimationUtility.CalculateTransformPath(key, miniLab);
                Vector3 restPos = key.localPosition;
                float scaleY = key.parent.lossyScale.y;

                var cIdle = CreateClip($"Key{i:00}_Idle");
                SetPosConst(cIdle, kPath, restPos);

                var cPress = CreateClip($"Key{i:00}_Press");
                SetSampledPos(cPress, kPath, 0.22f, 20, u =>
                {
                    float p = 0.22f * (1f - u);
                    float drop = .0045f * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(p * 8f)) / scaleY;
                    return restPos - Vector3.up * drop;
                });

                var lsm = new AnimatorStateMachine { name = $"Key{i:00}", hideFlags = HideFlags.HideInHierarchy };
                AssetDatabase.AddObjectToAsset(lsm, keyCtrl);
                var stI = AddState(lsm, "Idle", cIdle);
                var stP = AddState(lsm, "Press", cPress);
                lsm.defaultState = stI;
                AddTrans(stP, stI, 0f, true, 1f);

                layers[i] = new AnimatorControllerLayer
                {
                    name = $"Key{i:00}",
                    stateMachine = lsm,
                    defaultWeight = 1f,
                    blendingMode = AnimatorLayerBlendingMode.Override
                };
            }
            keyCtrl.layers = layers;
            EditorUtility.SetDirty(keyCtrl);
            desk.keyAnimator = EnsureAnimator(miniLab.gameObject, keyCtrl);

            Debug.Log("Migrated Workstation -> WorkstationRig.controller, MiniLabKeys.controller, 3 Constraints");
        }

        // ---------------------------------------------------------------------
        // 5. RoomTool (Articulated + Socketed/Ejecting + Magnets + Swing)
        // ---------------------------------------------------------------------
        private static void SetupRoomTools()
        {
            var allTools = Object.FindObjectsOfType<RoomTool>(true);
            var byKind = allTools.ToDictionary(t => t.kind);

            // 5A: Articulated moving-part tools
            void EvalPivot(RoomTool t, float amount, out Vector3 lp, out Vector3 le)
            {
                Quaternion q = Quaternion.AngleAxis(t.degrees * amount, t.axis);
                lp = t.pivot - q * t.pivot + t.travel * amount;
                le = (t.axis.normalized) * (t.degrees * amount);
            }

            // Case (discrete toggle 0 <-> 1 in 1/6s)
            {
                var t = byKind["Case"];
                string p = AnimationUtility.CalculateTransformPath(t.moving, t.transform);
                var ctrl = CreateController("Tool_Case");
                ctrl.AddParameter("Active", AnimatorControllerParameterType.Bool);
                var sm = ctrl.layers[0].stateMachine;
                float dur = 1f / 6f;

                var c0 = CreateClip("Tool_Case_Closed");
                SetPosConst(c0, p, Vector3.zero); SetEulerConst(c0, p, Vector3.zero);
                var c1 = CreateClip("Tool_Case_Open");
                EvalPivot(t, 1f, out var lp1, out var le1);
                SetPosConst(c1, p, lp1); SetEulerConst(c1, p, le1);

                var cOg = CreateClip("Tool_Case_Opening");
                SetSampledPos(cOg, p, dur, 16, u => { EvalPivot(t, u, out var lp, out _); return lp; });
                SetSampledEuler(cOg, p, dur, 16, u => { EvalPivot(t, u, out _, out var le); return le; });

                var cCg = CreateClip("Tool_Case_Closing");
                SetSampledPos(cCg, p, dur, 16, u => { EvalPivot(t, 1f - u, out var lp, out _); return lp; });
                SetSampledEuler(cCg, p, dur, 16, u => { EvalPivot(t, 1f - u, out _, out var le); return le; });

                var s0 = AddState(sm, "Closed", c0);
                var sOg = AddState(sm, "Opening", cOg);
                var s1 = AddState(sm, "Open", c1);
                var sCg = AddState(sm, "Closing", cCg);
                sm.defaultState = s0;
                AddTrans(s0, sOg, 0f).AddCondition(AnimatorConditionMode.If, 0, "Active");
                AddTrans(sOg, s1, 0f, true, 1f);
                AddTrans(s1, sCg, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Active");
                AddTrans(sCg, s0, 0f, true, 1f);
                AddTrans(sOg, sCg, 0.04f).AddCondition(AnimatorConditionMode.IfNot, 0, "Active");
                AddTrans(sCg, sOg, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Active");
                t.partAnimator = EnsureAnimator(t.gameObject, ctrl);
            }

            // Swatch (8-step 45-deg wheel)
            {
                var t = byKind["Swatch"];
                string p = AnimationUtility.CalculateTransformPath(t.moving, t.transform);
                var ctrl = CreateController("Tool_Swatch");
                ctrl.AddParameter("Step", AnimatorControllerParameterType.Int);
                var sm = ctrl.layers[0].stateMachine;
                var states = new AnimatorState[8];
                for (int i = 0; i < 8; i++)
                {
                    var clip = CreateClip($"Tool_Swatch_{i}");
                    SetEulerConst(clip, p, new Vector3(0f, i * 45f, 0f));
                    states[i] = AddState(sm, $"Step{i}", clip);
                }
                sm.defaultState = states[0];
                for (int i = 0; i < 8; i++)
                {
                    int next = (i + 1) % 8;
                    AddTrans(states[i], states[next], 45f / 260f).AddCondition(AnimatorConditionMode.Equals, next, "Step");
                }
                t.partAnimator = EnsureAnimator(t.gameObject, ctrl);
            }

            // Crimper (mechanical ratchet: pauses when Speed==0, releases after Latched)
            {
                var t = byKind["Crimper"];
                string p = AnimationUtility.CalculateTransformPath(t.moving, t.transform);
                var ctrl = CreateController("Tool_Crimper");
                ctrl.AddParameter("Press", AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
                var sm = ctrl.layers[0].stateMachine;
                float dur = 1f / 1.7f;

                var cOpen = CreateClip("Tool_Crimper_Open");
                SetPosConst(cOpen, p, Vector3.zero); SetEulerConst(cOpen, p, Vector3.zero);

                var cRatchet = CreateClip("Tool_Crimper_Ratchet");
                SetSampledPos(cRatchet, p, dur, 24, u => { EvalPivot(t, u, out var lp, out _); return lp; });
                SetSampledEuler(cRatchet, p, dur, 24, u => { EvalPivot(t, u, out _, out var le); return le; });

                var cLatched = CreateClip("Tool_Crimper_Latched");
                EvalPivot(t, 1f, out var lp1, out var le1);
                SetPosConst(cLatched, p, lp1); SetEulerConst(cLatched, p, le1);

                var cRel = CreateClip("Tool_Crimper_Release");
                SetSampledPos(cRel, p, dur, 24, u => { EvalPivot(t, 1f - u, out var lp, out _); return lp; });
                SetSampledEuler(cRel, p, dur, 24, u => { EvalPivot(t, 1f - u, out _, out var le); return le; });

                var sO = AddState(sm, "Open", cOpen);
                var sR = AddState(sm, "Ratcheting", cRatchet);
                sR.speedParameterActive = true;
                sR.speedParameter = "Speed";
                var sL = AddState(sm, "Latched", cLatched);
                var sE = AddState(sm, "Releasing", cRel);
                sm.defaultState = sO;

                AddTrans(sO, sR, 0f).AddCondition(AnimatorConditionMode.If, 0, "Press");
                AddTrans(sR, sL, 0f, true, 1f);
                AddTrans(sL, sE, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Press");
                AddTrans(sE, sO, 0f, true, 1f);
                t.partAnimator = EnsureAnimator(t.gameObject, ctrl);
            }

            // Melon (oscillating chomp loop)
            {
                var t = byKind["Melon"];
                string p = AnimationUtility.CalculateTransformPath(t.moving, t.transform);
                var ctrl = CreateController("Tool_Melon");
                ctrl.AddParameter("Active", AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Analog", AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Depth", AnimatorControllerParameterType.Float);
                var sm = ctrl.layers[0].stateMachine;

                var cRest = CreateClip("Tool_Melon_Rest");
                SetPosConst(cRest, p, Vector3.zero); SetEulerConst(cRest, p, Vector3.zero);

                float period = 2f * Mathf.PI / 11f;
                var cChomp = CreateClip("Tool_Melon_Chomp", loop: true);
                SetSampledPos(cChomp, p, period, 32, u =>
                {
                    float amt = .78f + .22f * Mathf.Sin(u * 2f * Mathf.PI);
                    EvalPivot(t, amt, out var lp, out _); return lp;
                });
                SetSampledEuler(cChomp, p, period, 32, u =>
                {
                    float amt = .78f + .22f * Mathf.Sin(u * 2f * Mathf.PI);
                    EvalPivot(t, amt, out _, out var le); return le;
                });

                var cAnalog = CreateClip("Tool_Melon_Analog");
                SetSampledPos(cAnalog, p, 1f, 20, u => { EvalPivot(t, u, out var lp, out _); return lp; });
                SetSampledEuler(cAnalog, p, 1f, 20, u => { EvalPivot(t, u, out _, out var le); return le; });

                var sR = AddState(sm, "Rest", cRest);
                var sC = AddState(sm, "Chomp", cChomp);
                var sA = AddState(sm, "Analog", cAnalog);
                sA.timeParameterActive = true;
                sA.timeParameter = "Depth";
                sm.defaultState = sR;

                AddTrans(sR, sC, 0.12f).AddCondition(AnimatorConditionMode.If, 0, "Active");
                AddTrans(sC, sR, 0.12f).AddCondition(AnimatorConditionMode.IfNot, 0, "Active");
                AddTrans(sR, sA, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Analog");
                AddTrans(sC, sA, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Analog");
                AddTrans(sA, sR, 0.04f).AddCondition(AnimatorConditionMode.IfNot, 0, "Analog");
                t.partAnimator = EnsureAnimator(t.gameObject, ctrl);
            }

            // Trigger/Press tools: TI84, Scissors, Tweezers, Caliper, Stripper, Dragon
            foreach (string kind in new[] { "TI84", "Scissors", "Tweezers", "Caliper", "Stripper", "Dragon" })
            {
                var t = byKind[kind];
                string p = AnimationUtility.CalculateTransformPath(t.moving, t.transform);
                var ctrl = CreateController($"Tool_{kind}");
                ctrl.AddParameter("Active", AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Analog", AnimatorControllerParameterType.Bool);
                ctrl.AddParameter("Depth", AnimatorControllerParameterType.Float);
                var sm = ctrl.layers[0].stateMachine;
                float dur = 1f / 6f;

                var c0 = CreateClip($"Tool_{kind}_Rest");
                SetPosConst(c0, p, Vector3.zero); SetEulerConst(c0, p, Vector3.zero);
                var c1 = CreateClip($"Tool_{kind}_Full");
                EvalPivot(t, 1f, out var lp1, out var le1);
                SetPosConst(c1, p, lp1); SetEulerConst(c1, p, le1);

                var cIn = CreateClip($"Tool_{kind}_Engage");
                SetSampledPos(cIn, p, dur, 16, u => { EvalPivot(t, u, out var lp, out _); return lp; });
                SetSampledEuler(cIn, p, dur, 16, u => { EvalPivot(t, u, out _, out var le); return le; });

                var cOut = CreateClip($"Tool_{kind}_Release");
                SetSampledPos(cOut, p, dur, 16, u => { EvalPivot(t, 1f - u, out var lp, out _); return lp; });
                SetSampledEuler(cOut, p, dur, 16, u => { EvalPivot(t, 1f - u, out _, out var le); return le; });

                var cAna = CreateClip($"Tool_{kind}_Analog");
                SetSampledPos(cAna, p, 1f, 20, u => { EvalPivot(t, u, out var lp, out _); return lp; });
                SetSampledEuler(cAna, p, 1f, 20, u => { EvalPivot(t, u, out _, out var le); return le; });

                var s0 = AddState(sm, "Rest", c0);
                var sIn = AddState(sm, "Engage", cIn);
                var s1 = AddState(sm, "Full", c1);
                var sOut = AddState(sm, "Release", cOut);
                var sA = AddState(sm, "Analog", cAna);
                sA.timeParameterActive = true;
                sA.timeParameter = "Depth";
                sm.defaultState = s0;

                AddTrans(s0, sIn, 0f).AddCondition(AnimatorConditionMode.If, 0, "Active");
                AddTrans(sIn, s1, 0f, true, 1f);
                AddTrans(s1, sOut, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Active");
                AddTrans(sOut, s0, 0f, true, 1f);
                AddTrans(sIn, sOut, 0.04f).AddCondition(AnimatorConditionMode.IfNot, 0, "Active");
                AddTrans(sOut, sIn, 0.04f).AddCondition(AnimatorConditionMode.If, 0, "Active");
                foreach (var st in new[] { s0, sIn, s1, sOut })
                    AddTrans(st, sA, 0.03f).AddCondition(AnimatorConditionMode.If, 0, "Analog");
                AddTrans(sA, s0, 0.03f).AddCondition(AnimatorConditionMode.IfNot, 0, "Analog");

                t.partAnimator = EnsureAnimator(t.gameObject, ctrl);
            }

            // 5B: Socketed & Ejecting tools (ParentConstraint + SocketEject Animator)
            var ejectCtrl = CreateController("SocketEject");
            ejectCtrl.AddParameter("Ejected", AnimatorControllerParameterType.Bool);
            var smE = ejectCtrl.layers[0].stateMachine;
            var eSeated = CreateClip("Socket_Seated");
            SetPosConst(eSeated, "Mount", Vector3.zero);
            var eMoving = CreateClip("Socket_Ejecting");
            SetSampledPos(eMoving, "Mount", 1f / 6f, 12, u => Vector3.up * (.095f * u));
            var eOut = CreateClip("Socket_Ejected");
            SetPosConst(eOut, "Mount", Vector3.up * .095f);

            var sES = AddState(smE, "Seated", eSeated);
            var sEM = AddState(smE, "Ejecting", eMoving);
            var sEO = AddState(smE, "Ejected", eOut);
            smE.defaultState = sES;
            AddTrans(sES, sEM, 0f).AddCondition(AnimatorConditionMode.If, 0, "Ejected");
            AddTrans(sEM, sEO, 0f, true, 1f);
            AddTrans(sEM, sES, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Ejected");
            AddTrans(sEO, sES, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Ejected");

            foreach (var t in allTools)
            {
                if (!t.socket) continue;
                var mount = EnsureChild(t.socket, "Mount");
                mount.localPosition = Vector3.zero;
                mount.localRotation = Quaternion.identity;
                var pc = EnsureComp<ParentConstraint>(t);
                SetupParentConstraint(pc, new[] { (mount, 1f, Vector3.zero, Vector3.zero) }, t.docked);
                t.seatConstraint = pc;
                if (t.kind == "Tray" || t.kind == "Driver")
                    t.socketAnimator = EnsureAnimator(t.socket.gameObject, ejectCtrl);
            }

            // 5C: Magnetic stacking (Odd, Round, SquareMag)
            var magList = allTools.Where(t => t.magnet).OrderBy(t => t.kind).ToArray();
            foreach (var m in magList)
            {
                var posF = EnsureChild(m.transform, "FacePos");
                posF.localPosition = new Vector3(0f, .0092f, 0f);
                posF.localRotation = Quaternion.identity;
                var negF = EnsureChild(m.transform, "FaceNeg");
                negF.localPosition = new Vector3(0f, -.0092f, 0f);
                negF.localRotation = Quaternion.identity;
            }
            foreach (var m in magList)
            {
                var partners = magList.Where(o => o != m).ToArray();
                m.magnetPartners = partners;
                var pc = EnsureComp<ParentConstraint>(m);
                var sources = new List<(Transform, float, Vector3, Vector3)>();
                foreach (var p in partners)
                {
                    sources.Add((p.transform.Find("FacePos"), 0f, Vector3.zero, Vector3.zero));
                    sources.Add((p.transform.Find("FaceNeg"), 0f, Vector3.zero, Vector3.zero));
                }
                SetupParentConstraint(pc, sources.ToArray(), false);
                m.magnetConstraint = pc;
            }

            // 5D: Swinging tools (Pouch & Meter) via SpringJoint + AimConstraint + ParentConstraint + Animator
            var assemblyRoot = GameObject.Find("Room Assembly").transform;

            // Pouch
            {
                var pouch = byKind["Pouch"];
                var part0 = pouch.moving; // Part0
                var restRef = EnsureChild(pouch.transform, "PouchRestRef");
                restRef.localPosition = Vector3.zero;
                restRef.localRotation = Quaternion.identity;

                var swingPivot = EnsureChild(pouch.transform, "PouchSwingPivot");
                swingPivot.localPosition = Vector3.up * .24f;
                swingPivot.localRotation = Quaternion.identity;

                var swingRef = EnsureChild(swingPivot, "PouchSwingRef");
                swingRef.localPosition = Vector3.down * .24f;
                swingRef.localRotation = Quaternion.identity;

                var bob = EnsureChild(assemblyRoot, "PouchPendulumBob");
                bob.position = swingPivot.position + Vector3.down * .24f;
                var bobRb = EnsureComp<Rigidbody>(bob);
                bobRb.mass = 1f;
                bobRb.drag = 1.5f;
                bobRb.angularDrag = 2f;
                bobRb.useGravity = true;
                bobRb.isKinematic = false;
                var sj = EnsureComp<SpringJoint>(bob);
                sj.connectedBody = pouch.body;
                sj.autoConfigureConnectedAnchor = false;
                sj.connectedAnchor = Vector3.up * .24f;
                sj.anchor = Vector3.up * .24f;
                sj.spring = 65f;
                sj.damper = 6f;
                sj.minDistance = 0f;
                sj.maxDistance = .13f;

                var aim = EnsureComp<AimConstraint>(swingPivot);
                SetupAimConstraint(aim, bob, Vector3.down, Vector3.forward,
                    AimConstraint.WorldUpType.ObjectUp, pouch.transform, Vector3.up, Vector3.zero,
                    Axis.X | Axis.Y | Axis.Z, true);

                var pc = EnsureComp<ParentConstraint>(part0);
                SetupParentConstraint(pc, new[]
                {
                    (restRef, 1f, Vector3.zero, Vector3.zero),
                    (swingRef, 0f, Vector3.zero, Vector3.zero)
                }, true);

                string pPart0 = AnimationUtility.CalculateTransformPath(part0, pouch.transform);
                var ctrl = CreateController("Tool_Pouch");
                ctrl.AddParameter("Held", AnimatorControllerParameterType.Bool);
                var sm = ctrl.layers[0].stateMachine;

                var cDock = CreateClip("Tool_Pouch_Docked");
                SetCurve(cDock, pPart0, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(1f));
                SetCurve(cDock, pPart0, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(0f));

                var cHang = CreateClip("Tool_Pouch_Hanging");
                SetCurve(cHang, pPart0, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(0f));
                SetCurve(cHang, pPart0, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(1f));

                var sD = AddState(sm, "Docked", cDock);
                var sH = AddState(sm, "Hanging", cHang);
                sm.defaultState = sD;
                AddTrans(sD, sH, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Held");
                AddTrans(sH, sD, 0.25f).AddCondition(AnimatorConditionMode.IfNot, 0, "Held");
                pouch.partAnimator = EnsureAnimator(pouch.gameObject, ctrl);
            }

            // Meter (Red & Black probes hanging via SpringJoint + AimConstraint + PositionConstraint + ParentConstraint + Animator)
            {
                var meter = byKind["Meter"];
                Vector3 redEntry = new Vector3(.09f, .006f, .069f);
                Vector3 blackEntry = new Vector3(.084f, .006f, .047f);
                Vector3 redMount = new Vector3(.084f, .039f, 0f);
                Vector3 blackMount = new Vector3(.066f, .04f, -.033f);

                var redRestRef = EnsureChild(meter.transform, "RedRestRef");
                redRestRef.localPosition = Vector3.zero; redRestRef.localRotation = Quaternion.identity;
                var blackRestRef = EnsureChild(meter.transform, "BlackRestRef");
                blackRestRef.localPosition = Vector3.zero; blackRestRef.localRotation = Quaternion.identity;

                var bob = EnsureChild(assemblyRoot, "MeterPendulumBob");
                bob.position = meter.transform.TransformPoint(redMount) + Vector3.down * .255f;
                var bobRb = EnsureComp<Rigidbody>(bob);
                bobRb.mass = 1f;
                bobRb.drag = 1.5f;
                bobRb.angularDrag = 2f;
                bobRb.useGravity = true;
                bobRb.isKinematic = false;
                var sj = EnsureComp<SpringJoint>(bob);
                sj.connectedBody = meter.body;
                sj.autoConfigureConnectedAnchor = false;
                sj.connectedAnchor = redMount;
                sj.anchor = Vector3.up * .255f;
                sj.spring = 65f;
                sj.damper = 6f;
                sj.minDistance = 0f;
                sj.maxDistance = .13f;

                // RedHangPivot sits at MeterBob's position and aims (1,0,-0.25) along the drop vector
                var meterOrigin = EnsureChild(meter.transform, "MeterDropOrigin");
                meterOrigin.localPosition = redMount;
                meterOrigin.localRotation = Quaternion.identity;

                var aimHolder = EnsureChild(meterOrigin, "MeterDropAim");
                aimHolder.localPosition = Vector3.zero;
                aimHolder.localRotation = Quaternion.identity;
                var dropAim = EnsureComp<AimConstraint>(aimHolder);
                SetupAimConstraint(dropAim, bob, new Vector3(1f, 0f, -.25f).normalized, Vector3.up,
                    AimConstraint.WorldUpType.ObjectUp, meter.transform, Vector3.up, Vector3.zero,
                    Axis.X | Axis.Y | Axis.Z, true);

                var redHangPivot = EnsureChild(meter.transform, "RedHangPivot");
                var redPosC = EnsureComp<PositionConstraint>(redHangPivot);
                SetupPositionConstraint(redPosC, new[] { (bob, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);
                var redRotC = EnsureComp<RotationConstraint>(redHangPivot);
                SetupRotationConstraint(redRotC, aimHolder, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

                var redHangRef = EnsureChild(redHangPivot, "RedHangRef");
                redHangRef.localPosition = -redEntry;
                redHangRef.localRotation = Quaternion.identity;

                var blackMountRef = EnsureChild(meter.transform, "BlackMountRef");
                blackMountRef.localPosition = blackMount;
                blackMountRef.localRotation = Quaternion.identity;

                var blackHangPivot = EnsureChild(meter.transform, "BlackHangPivot");
                var blackPosC = EnsureComp<PositionConstraint>(blackHangPivot);
                SetupPositionConstraint(blackPosC, new[] { (bob, 0.86f), (blackMountRef, 0.14f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);
                var blackRotC = EnsureComp<RotationConstraint>(blackHangPivot);
                SetupRotationConstraint(blackRotC, aimHolder, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

                var blackHangRef = EnsureChild(blackHangPivot, "BlackHangRef");
                blackHangRef.localPosition = -blackEntry;
                blackHangRef.localRotation = Quaternion.identity;

                var pcRed = EnsureComp<ParentConstraint>(meter.probeRed);
                SetupParentConstraint(pcRed, new[]
                {
                    (redRestRef, 1f, Vector3.zero, Vector3.zero),
                    (redHangRef, 0f, Vector3.zero, Vector3.zero)
                }, true);

                var pcBlack = EnsureComp<ParentConstraint>(meter.probeBlack);
                SetupParentConstraint(pcBlack, new[]
                {
                    (blackRestRef, 1f, Vector3.zero, Vector3.zero),
                    (blackHangRef, 0f, Vector3.zero, Vector3.zero)
                }, true);

                string pRed = AnimationUtility.CalculateTransformPath(meter.probeRed, meter.transform);
                string pBlack = AnimationUtility.CalculateTransformPath(meter.probeBlack, meter.transform);
                var ctrl = CreateController("Tool_Meter");
                ctrl.AddParameter("Held", AnimatorControllerParameterType.Bool);
                var sm = ctrl.layers[0].stateMachine;

                var cDock = CreateClip("Tool_Meter_Docked");
                SetCurve(cDock, pRed, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(1f));
                SetCurve(cDock, pRed, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(0f));
                SetCurve(cDock, pBlack, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(1f));
                SetCurve(cDock, pBlack, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(0f));

                var cHang = CreateClip("Tool_Meter_Hanging");
                SetCurve(cHang, pRed, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(0f));
                SetCurve(cHang, pRed, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(1f));
                SetCurve(cHang, pBlack, typeof(ParentConstraint), "m_Sources.Array.data[0].weight", ConstCurve(0f));
                SetCurve(cHang, pBlack, typeof(ParentConstraint), "m_Sources.Array.data[1].weight", ConstCurve(1f));

                var sD = AddState(sm, "Docked", cDock);
                var sH = AddState(sm, "Hanging", cHang);
                sm.defaultState = sD;
                AddTrans(sD, sH, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Held");
                AddTrans(sH, sD, 0.25f).AddCondition(AnimatorConditionMode.IfNot, 0, "Held");
                meter.partAnimator = EnsureAnimator(meter.gameObject, ctrl);
            }

            Debug.Log("Migrated RoomTools -> 12 tool Animators + Socket/Magnet/Swing Constraints");
        }

        // ---------------------------------------------------------------------
        // 6. PhoneStand (AimConstraint + RotationConstraint + ParentConstraint + 1D IK Animator)
        // ---------------------------------------------------------------------
        private static void SetupPhoneStand()
        {
            var phone = Object.FindObjectOfType<PhoneStand>(true);
            if (!phone) throw new Exception("Missing PhoneStand");
            var geometry = GameObject.Find("Room Geometry").transform;

            // Ensure clean rest transforms before building hierarchy
            if (phone.gripConstraint) phone.gripConstraint.constraintActive = false;
            if (phone.swivelAim) phone.swivelAim.constraintActive = false;
            if (phone.axisAim) phone.axisAim.constraintActive = false;

            var rigRoot = EnsureChild(geometry, "PhoneStandRig");
            rigRoot.position = phone.swivel.position;
            rigRoot.rotation = Quaternion.identity;

            // Compute exact bone vectors from current rest positions
            Vector3 swivelPos = phone.swivel.position;
            Vector3 lowerPos = phone.lower.position;
            Vector3 upperPos = phone.upper.position;
            Vector3 headPos = phone.head.position;

            Vector3 first = upperPos - lowerPos;
            Vector3 second = headPos - upperPos;
            float a = first.magnitude;
            float b = second.magnitude;
            float restA = Mathf.Atan2(first.y, -first.z) * Mathf.Rad2Deg;
            float restB = Mathf.Atan2(second.y, -second.z) * Mathf.Rad2Deg;
            float minDist = 0.2f;
            float maxDist = a + b - 0.002f;
            float dRest = Vector3.Distance(lowerPos, headPos);
            float dirRest = Mathf.Atan2(headPos.y - lowerPos.y, -(headPos.z - lowerPos.z)) * Mathf.Rad2Deg;

            // Build parented chain keeping child meshes intact in world space
            phone.swivel.SetParent(rigRoot, true);
            phone.swivel.localPosition = Vector3.zero;
            phone.swivel.localRotation = Quaternion.identity;

            var aimAxis = EnsureChild(phone.swivel, "AimAxis");
            aimAxis.localPosition = Vector3.zero;
            aimAxis.localRotation = Quaternion.Euler(dirRest, 0f, 0f);

            // Preserve world pose of P_BoomLower / Upper / Head meshes while setting joint local offsets
            var lowerMesh = phone.lower.GetChild(0);
            var upperMesh = phone.upper.GetChild(0);
            var headMesh = phone.head.GetChild(0);
            Vector3 lmPos = lowerMesh.position; Quaternion lmRot = lowerMesh.rotation;
            Vector3 umPos = upperMesh.position; Quaternion umRot = upperMesh.rotation;
            Vector3 hmPos = headMesh.position; Quaternion hmRot = headMesh.rotation;

            float bendRest = Mathf.Acos(Mathf.Clamp((dRest * dRest + a * a - b * b) / (2f * dRest * a), -1f, 1f)) * Mathf.Rad2Deg;
            float elbowRest = Mathf.Acos(Mathf.Clamp((dRest * dRest - a * a - b * b) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;

            phone.lower.SetParent(aimAxis, false);
            phone.lower.localPosition = Vector3.zero;
            phone.lower.localRotation = Quaternion.Euler(bendRest - restA, 0f, 0f);

            phone.upper.SetParent(phone.lower, false);
            phone.upper.localPosition = first;
            phone.upper.localRotation = Quaternion.Euler(restA - restB - elbowRest, 0f, 0f);

            phone.head.SetParent(phone.upper, false);
            phone.head.localPosition = second;
            phone.head.rotation = Quaternion.identity;

            lowerMesh.SetPositionAndRotation(lmPos, lmRot);
            upperMesh.SetPositionAndRotation(umPos, umRot);
            headMesh.SetPositionAndRotation(hmPos, hmRot);

            // TargetFrame tracks grip position & swivel rotation -> HeadTarget at -gripOffset
            var targetFrame = EnsureChild(geometry, "PhoneTargetFrame");
            targetFrame.SetPositionAndRotation(phone.transform.position, phone.swivel.rotation);
            var tfPos = EnsureComp<PositionConstraint>(targetFrame);
            SetupPositionConstraint(tfPos, new[] { (phone.transform, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);
            var tfRot = EnsureComp<RotationConstraint>(targetFrame);
            SetupRotationConstraint(tfRot, phone.swivel, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

            var headTarget = EnsureChild(targetFrame, "HeadTarget");
            headTarget.localPosition = -phone.gripOffset;
            headTarget.localRotation = Quaternion.identity;

            // Constraints
            float yawBias = -Mathf.Atan2(-phone.gripOffset.x, -phone.gripOffset.z + .4119f) * Mathf.Rad2Deg;
            var swivelAim = EnsureComp<AimConstraint>(phone.swivel);
            SetupAimConstraint(swivelAim, phone.transform, Vector3.back, Vector3.up,
                AimConstraint.WorldUpType.Vector, null, Vector3.up, new Vector3(0f, yawBias, 0f), Axis.Y, false);

            var axisAim = EnsureComp<AimConstraint>(aimAxis);
            SetupAimConstraint(axisAim, headTarget, Vector3.back, Vector3.up,
                AimConstraint.WorldUpType.ObjectUp, phone.swivel, Vector3.up, Vector3.zero, Axis.X, false);

            var headRot = EnsureComp<RotationConstraint>(phone.head);
            SetupRotationConstraint(headRot, phone.swivel, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);

            var gripCon = EnsureComp<ParentConstraint>(phone);
            SetupParentConstraint(gripCon, new[] { (phone.head, 1f, phone.gripOffset, Vector3.zero) }, true);

            // 1D Distance IK Animator
            string pLower = AnimationUtility.CalculateTransformPath(phone.lower, rigRoot);
            string pUpper = AnimationUtility.CalculateTransformPath(phone.upper, rigRoot);
            var ctrl = CreateController("PhoneStandIK");
            ctrl.AddParameter(new AnimatorControllerParameter
            {
                name = "Dist",
                type = AnimatorControllerParameterType.Float,
                defaultFloat = Mathf.Clamp01((dRest - minDist) / (maxDist - minDist))
            });
            var sm = ctrl.layers[0].stateMachine;

            var clip = CreateClip("PhoneStand_IK");
            SetSampledEuler(clip, pLower, 1f, 60, u =>
            {
                float d = Mathf.Lerp(minDist, maxDist, u);
                float bend = Mathf.Acos(Mathf.Clamp((d * d + a * a - b * b) / (2f * d * a), -1f, 1f)) * Mathf.Rad2Deg;
                return new Vector3(bend - restA, 0f, 0f);
            });
            SetSampledEuler(clip, pUpper, 1f, 60, u =>
            {
                float d = Mathf.Lerp(minDist, maxDist, u);
                float elbow = Mathf.Acos(Mathf.Clamp((d * d - a * a - b * b) / (2f * a * b), -1f, 1f)) * Mathf.Rad2Deg;
                return new Vector3(restA - restB - elbow, 0f, 0f);
            });

            var st = AddState(sm, "IK", clip);
            st.timeParameterActive = true;
            st.timeParameter = "Dist";
            sm.defaultState = st;

            phone.ikAnimator = EnsureAnimator(rigRoot.gameObject, ctrl);
            phone.headTarget = headTarget;
            phone.swivelAim = swivelAim;
            phone.axisAim = axisAim;
            phone.gripConstraint = gripCon;
            phone.minDist = minDist;
            phone.maxDist = maxDist;

            Debug.Log($"Migrated PhoneStand -> PhoneStandIK.controller + 5 Constraints (a={a:F4}, b={b:F4}, dRest={dRest:F4})");
        }

        // ---------------------------------------------------------------------
        // 7. WindowHandle & WindowBlinds
        // ---------------------------------------------------------------------
        private static void SetupWindow()
        {
            var handle = Object.FindObjectOfType<WindowHandle>(true);
            var blinds = Object.FindObjectOfType<WindowBlinds>(true);
            if (!handle || !blinds) throw new Exception("Missing WindowHandle or WindowBlinds");
            var root = handle.transform.parent; // Window interactions

            // WindowHandle Animator (hinge yaw + rain lowpass cutoff + rain volume)
            string pHinge = AnimationUtility.CalculateTransformPath(handle.hinge, root);
            string pRain = AnimationUtility.CalculateTransformPath(handle.rain.transform, root);

            var ctrl = CreateController("WindowCasement");
            ctrl.AddParameter("Opening", AnimatorControllerParameterType.Float);
            var sm = ctrl.layers[0].stateMachine;

            var clip = CreateClip("Window_Opening");
            SetSampledEuler(clip, pHinge, 1f, 60, u => new Vector3(0f, -68f * u, 0f));
            SetSampledFloat(clip, pRain, typeof(AudioLowPassFilter), "m_CutoffFrequency", 1f, 60, u => 420f * Mathf.Pow(40f, u));
            SetSampledFloat(clip, pRain, typeof(AudioSource), "m_Volume", 1f, 60, u => 0.5f * Mathf.Sqrt(u));

            var st = AddState(sm, "Opening", clip);
            st.timeParameterActive = true;
            st.timeParameter = "Opening";
            sm.defaultState = st;

            handle.windowAnimator = EnsureAnimator(root.gameObject, ctrl);

            var vrGrip = EnsureComp<PositionConstraint>(handle);
            SetupPositionConstraint(vrGrip, new[] { (handle.lever, 1f) }, Vector3.zero, Axis.Y | Axis.Z, false);
            vrGrip.translationAtRest = new Vector3(-.034f, handle.lever.position.y, handle.lever.position.z);
            handle.vrGripConstraint = vrGrip;

            // WindowBlinds Anchor Animator + PositionConstraint
            var anchor = EnsureChild(root, "BlindAnchor");
            anchor.position = blinds.rest;
            Vector3 anchorRestLocal = anchor.localPosition;

            var bCtrl = CreateController("WindowBlindsAnchor");
            bCtrl.AddParameter("Lift", AnimatorControllerParameterType.Float);
            var bSm = bCtrl.layers[0].stateMachine;
            var bClip = CreateClip("WindowBlinds_Lift");
            SetSampledPos(bClip, "", 1f, 10, u => anchorRestLocal + Vector3.up * (1.041f * u));
            var bSt = AddState(bSm, "Lift", bClip);
            bSt.timeParameterActive = true;
            bSt.timeParameter = "Lift";
            bSm.defaultState = bSt;

            blinds.blindAnimator = EnsureAnimator(anchor.gameObject, bCtrl);
            blinds.restAnchor = anchor;
            var rc = EnsureComp<PositionConstraint>(blinds);
            SetupPositionConstraint(rc, new[] { (anchor, 1f) }, Vector3.zero, Axis.X | Axis.Y | Axis.Z, true);
            blinds.restConstraint = rc;

            Debug.Log("Migrated WindowHandle & WindowBlinds -> Animators & PositionConstraints");
        }

        // ---------------------------------------------------------------------
        // 8. WallMirror
        // ---------------------------------------------------------------------
        private static void SetupWallMirror()
        {
            var mirror = Object.FindObjectOfType<WallMirror>(true);
            if (!mirror) throw new Exception("Missing WallMirror");
            var root = mirror.wall;
            string pRef = AnimationUtility.CalculateTransformPath(mirror.reflection.transform, root);

            var ctrl = CreateController("WallMirror");
            ctrl.AddParameter("Visible", AnimatorControllerParameterType.Bool);
            var sm = ctrl.layers[0].stateMachine;
            float dur = 0.94f;

            var cHid = CreateClip("WallMirror_Hidden");
            SetCurve(cHid, pRef, typeof(GameObject), "m_IsActive", ConstCurve(0f));
            SetCurve(cHid, pRef, typeof(MeshRenderer), "material._Sweep", ConstCurve(0f));

            var cShow = CreateClip("WallMirror_Shown");
            SetCurve(cShow, pRef, typeof(GameObject), "m_IsActive", ConstCurve(1f));
            SetCurve(cShow, pRef, typeof(MeshRenderer), "material._Sweep", ConstCurve(1f));

            var cOpen = CreateClip("WallMirror_Opening");
            SetCurve(cOpen, pRef, typeof(GameObject), "m_IsActive", ConstCurve(1f, dur));
            SetSampledFloat(cOpen, pRef, typeof(MeshRenderer), "material._Sweep", dur, 60, u => u * (1.6f - 0.6f * u));

            var cClose = CreateClip("WallMirror_Closing");
            SetCurve(cClose, pRef, typeof(GameObject), "m_IsActive", ConstCurve(1f, dur));
            SetSampledFloat(cClose, pRef, typeof(MeshRenderer), "material._Sweep", dur, 60, u => u * (1.6f - 0.6f * u));

            var sH = AddState(sm, "Hidden", cHid);
            var sO = AddState(sm, "Opening", cOpen);
            var sS = AddState(sm, "Shown", cShow);
            var sC = AddState(sm, "Closing", cClose);
            sm.defaultState = sH;

            AddTrans(sH, sO, 0f).AddCondition(AnimatorConditionMode.If, 0, "Visible");
            AddTrans(sO, sS, 0f, true, 1f);
            AddTrans(sS, sC, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Visible");
            AddTrans(sC, sH, 0f, true, 1f);

            mirror.mirrorAnimator = EnsureAnimator(root.gameObject, ctrl);
            Debug.Log("Migrated WallMirror -> WallMirror.controller");
        }

        // ---------------------------------------------------------------------
        // 9. OfficeChair (Headrest grip ParentConstraint)
        // ---------------------------------------------------------------------
        private static void SetupOfficeChair()
        {
            var chair = Object.FindObjectOfType<OfficeChair>(true);
            if (!chair) throw new Exception("Missing OfficeChair");
            var anchor = EnsureChild(chair.swivel, "HeadrestAnchor");
            anchor.localPosition = chair.headrest;
            anchor.localRotation = Quaternion.identity;

            var pc = EnsureComp<ParentConstraint>(chair);
            SetupParentConstraint(pc, new[] { (anchor, 1f, Vector3.zero, Vector3.zero) }, true);
            chair.gripConstraint = pc;

            Debug.Log("Migrated OfficeChair -> Headrest ParentConstraint");
        }

        // ---------------------------------------------------------------------
        // 10. Prism (Prefab + Scene instance)
        // ---------------------------------------------------------------------
        private static void SetupPrism(UnityEngine.SceneManagement.Scene scene)
        {
            var ctrl = CreateController("PrismLight");
            ctrl.AddParameter(new AnimatorControllerParameter
            {
                name = "Lit",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = true
            });
            var sm = ctrl.layers[0].stateMachine;
            float dur = 1f / 9f;

            var cOn = CreateClip("Prism_On");
            SetCurve(cOn, "Caustics", typeof(GameObject), "m_IsActive", ConstCurve(1f));
            SetCurve(cOn, "Glass", typeof(MeshRenderer), "material._Light", ConstCurve(1f));
            SetCurve(cOn, "Caustics", typeof(MeshRenderer), "material._Light", ConstCurve(1f));

            var cOff = CreateClip("Prism_Off");
            SetCurve(cOff, "Caustics", typeof(GameObject), "m_IsActive", ConstCurve(0f));
            SetCurve(cOff, "Glass", typeof(MeshRenderer), "material._Light", ConstCurve(0f));
            SetCurve(cOff, "Caustics", typeof(MeshRenderer), "material._Light", ConstCurve(0f));

            var cOut = CreateClip("Prism_FadeOut");
            SetCurve(cOut, "Caustics", typeof(GameObject), "m_IsActive", ConstCurve(1f, dur));
            SetSampledFloat(cOut, "Glass", typeof(MeshRenderer), "material._Light", dur, 10, u => 1f - u);
            SetSampledFloat(cOut, "Caustics", typeof(MeshRenderer), "material._Light", dur, 10, u => 1f - u);

            var cIn = CreateClip("Prism_FadeIn");
            SetCurve(cIn, "Caustics", typeof(GameObject), "m_IsActive", ConstCurve(1f, dur));
            SetSampledFloat(cIn, "Glass", typeof(MeshRenderer), "material._Light", dur, 10, u => u);
            SetSampledFloat(cIn, "Caustics", typeof(MeshRenderer), "material._Light", dur, 10, u => u);

            var sOn = AddState(sm, "On", cOn);
            var sOut = AddState(sm, "FadeOut", cOut);
            var sOff = AddState(sm, "Off", cOff);
            var sIn = AddState(sm, "FadeIn", cIn);
            sm.defaultState = sOn;

            AddTrans(sOn, sOut, 0f).AddCondition(AnimatorConditionMode.IfNot, 0, "Lit");
            AddTrans(sOut, sOff, 0f, true, 1f);
            AddTrans(sOff, sIn, 0f).AddCondition(AnimatorConditionMode.If, 0, "Lit");
            AddTrans(sIn, sOn, 0f, true, 1f);
            AddTrans(sOut, sIn, 0.02f).AddCondition(AnimatorConditionMode.If, 0, "Lit");
            AddTrans(sIn, sOut, 0.02f).AddCondition(AnimatorConditionMode.IfNot, 0, "Lit");

            // Update Prism prefab asset
            using (var scope = new PrefabUtility.EditPrefabContentsScope(PrismPrefabPath))
            {
                var p = scope.prefabContentsRoot.GetComponent<Prism>();
                p.lightAnimator = EnsureAnimator(scope.prefabContentsRoot, ctrl);
                UdonSharpEditorUtility.CopyProxyToUdon(p);
                EditorUtility.SetDirty(p);
                EditorUtility.SetDirty(UdonSharpEditorUtility.GetBackingUdonBehaviour(p));
            }

            // Ensure scene instance matches
            var scenePrism = Object.FindObjectOfType<Prism>(true);
            if (scenePrism)
            {
                scenePrism.lightAnimator = EnsureAnimator(scenePrism.gameObject, ctrl);
                PrefabUtility.RecordPrefabInstancePropertyModifications(scenePrism);
                PrefabUtility.RecordPrefabInstancePropertyModifications(UdonSharpEditorUtility.GetBackingUdonBehaviour(scenePrism));
            }

            Debug.Log("Migrated Prism -> PrismLight.controller");
        }
    }
}
