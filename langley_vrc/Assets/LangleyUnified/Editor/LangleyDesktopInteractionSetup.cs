using System;
using System.IO;
using System.Linq;
using UdonSharp;
using UdonSharpEditor;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using VRC.Udon;
using Object = UnityEngine.Object;

namespace Langley.Unified.Editor
{
    /// <summary>
    /// Upgrades Desk Workstation (Desktop, Music Player + Rimmas, Affinity Drawing Tablet, Blender Trackball,
    /// FL Studio/Pianoteq MIDI Keyboard + HandPan F4 + Physical & VR Finger Key Collisions)
    /// and Notebook Orbbec Gemini 335 4-Panel Viewer (Color, Depth, Real White-Wall IR Dot-Matrix w/ 4x6 grid, Live IMU)
    /// directly inside Assets/LangleyUnified/LangleyRoom_Unified.unity without touching Assets/Langley/ or lightmaps!
    /// </summary>
    public static class LangleyDesktopInteractionSetup
    {
        private const string BaseDir = "Assets/LangleyUnified";
        private const string ScenePath = BaseDir + "/LangleyRoom_Unified.unity";
        private const string ScreensDir = BaseDir + "/Textures/Screens";
        private const string AudioDir = BaseDir + "/Audio";
        private const string MaterialsDir = BaseDir + "/Materials";
        private const string ScriptsDir = BaseDir + "/Scripts";
        private const string ShotDir = "../.work/unity_pipeline/desktop_checks";

        private static void ConfigureAssets()
        {
            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // Screen UI textures: crisp 2048 sRGB with bilinear filtering + aniso
            foreach (var fn in new[] { "DisplayDesktop.png", "DisplayMusicPlayer.png", "DisplayAffinity.png", "DisplayFLStudio.png", "DisplayOrbbecViewer.png" })
            {
                string path = $"{ScreensDir}/{fn}";
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!ti) throw new Exception("Missing screen texture: " + path);
                bool changed = false;
                if (ti.maxTextureSize != 2048) { ti.maxTextureSize = 2048; changed = true; }
                if (!ti.sRGBTexture) { ti.sRGBTexture = true; changed = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
                if (ti.anisoLevel != 4) { ti.anisoLevel = 4; changed = true; }
                if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
                if (ti.wrapMode != TextureWrapMode.Clamp) { ti.wrapMode = TextureWrapMode.Clamp; changed = true; }
                if (changed) ti.SaveAndReimport();
            }

            // Real white-wall Orbbec IR dot-matrix capture: linear single-channel repeat texture
            {
                string path = $"{ScreensDir}/IrDotMatrix.png";
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (!ti) throw new Exception("Missing IR dot-matrix texture: " + path);
                bool changed = false;
                if (ti.maxTextureSize != 1024) { ti.maxTextureSize = 1024; changed = true; }
                if (ti.sRGBTexture) { ti.sRGBTexture = false; changed = true; }
                if (!ti.mipmapEnabled) { ti.mipmapEnabled = true; changed = true; }
                if (ti.npotScale != TextureImporterNPOTScale.None) { ti.npotScale = TextureImporterNPOTScale.None; changed = true; }
                if (ti.wrapMode != TextureWrapMode.Repeat) { ti.wrapMode = TextureWrapMode.Repeat; changed = true; }
                if (ti.textureCompression != TextureImporterCompression.CompressedHQ) { ti.textureCompression = TextureImporterCompression.CompressedHQ; changed = true; }
                if (changed) ti.SaveAndReimport();
            }

            // Music track: Rimmas.ogg -> Streaming Vorbis (minimal RAM footprint!)
            {
                string path = $"{AudioDir}/Rimmas.ogg";
                var ai = AssetImporter.GetAtPath(path) as AudioImporter;
                if (!ai) throw new Exception("Missing music clip: " + path);
                var ss = ai.defaultSampleSettings;
                ss.loadType = AudioClipLoadType.Streaming;
                ss.compressionFormat = AudioCompressionFormat.Vorbis;
                ss.quality = 0.7f;
                ai.defaultSampleSettings = ss;
                ai.forceToMono = false;
                ai.SaveAndReimport();
            }

            // MIDI Hand Pan F4 sample: DecompressOnLoad + ForceToMono (3D spatialBlend=1, zero-latency polyphony)
            {
                string path = $"{AudioDir}/MidiHandPan_F4.wav";
                var ai = AssetImporter.GetAtPath(path) as AudioImporter;
                if (!ai) throw new Exception("Missing MIDI sample: " + path);
                var ss = ai.defaultSampleSettings;
                ss.loadType = AudioClipLoadType.DecompressOnLoad;
                ss.compressionFormat = AudioCompressionFormat.PCM;
                ai.defaultSampleSettings = ss;
                ai.forceToMono = true;
                ai.SaveAndReimport();
            }

            // Ensure UdonSharpProgramAssets exist and compile cleanly
            foreach (var name in new[] { "UnifiedWorkstation", "UnifiedDeskInput", "UnifiedMidiKeySensor", "UnifiedDeskGrip", "UnifiedOrbbecLaptop" })
            {
                string cs = $"{ScriptsDir}/{name}.cs";
                string asset = $"{ScriptsDir}/{name}.asset";
                var ms = AssetDatabase.LoadAssetAtPath<MonoScript>(cs);
                if (!ms) throw new Exception("Missing script: " + cs);
                if (!AssetDatabase.LoadAssetAtPath<UdonSharpProgramAsset>(asset))
                {
                    var p = ScriptableObject.CreateInstance<UdonSharpProgramAsset>();
                    p.sourceCsScript = ms;
                    p.ScriptVersion = UdonSharpProgramVersion.CurrentVersion;
                    AssetDatabase.CreateAsset(p, asset);
                }
            }
            AssetDatabase.SaveAssets();
            UdonSharp.Compiler.UdonSharpCompilerV1.CompileSync();
            Debug.Log("[LangleyDesktopSetup] Assets configured & UdonSharp compiled.");
        }

        private static void DestroyUdonWithBacking(UdonSharpBehaviour ub)
        {
            if (!ub) return;
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(ub);
            Object.DestroyImmediate(ub);
            if (backing) Object.DestroyImmediate(backing);
        }

        private static void SyncUdon(UdonSharpBehaviour ub)
        {
            if (!ub) return;
            UdonSharpEditorUtility.CopyProxyToUdon(ub);
            EditorUtility.SetDirty(ub);
            if (PrefabUtility.IsPartOfPrefabInstance(ub))
                PrefabUtility.RecordPrefabInstancePropertyModifications(ub);
            var backing = UdonSharpEditorUtility.GetBackingUdonBehaviour(ub);
            if (backing)
            {
                EditorUtility.SetDirty(backing);
                if (PrefabUtility.IsPartOfPrefabInstance(backing))
                    PrefabUtility.RecordPrefabInstancePropertyModifications(backing);
            }
        }

        [MenuItem("Langley/Unified/Apply Desktop & Orbbec Interactions")]
        public static void Apply()
        {
            ConfigureAssets();

            var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            // Hydrate all existing UdonSharp proxies before reading
            foreach (var ub in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
                UdonSharpEditorUtility.CopyUdonToProxy(ub);

            var texDesktop = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/DisplayDesktop.png");
            var texMusic = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/DisplayMusicPlayer.png");
            var texAffinity = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/DisplayAffinity.png");
            var texBlender = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Langley/Textures/DisplayblenderUI.png");
            var texFL = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/DisplayFLStudio.png");
            var texOrbbec = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/DisplayOrbbecViewer.png");
            var texIrDots = AssetDatabase.LoadAssetAtPath<Texture2D>($"{ScreensDir}/IrDotMatrix.png");
            var clipRimmas = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/Rimmas.ogg");
            var clipMidi = AssetDatabase.LoadAssetAtPath<AudioClip>($"{AudioDir}/MidiHandPan_F4.wav");

            if (!texDesktop || !texMusic || !texAffinity || !texBlender || !texFL || !texOrbbec || !texIrDots || !clipRimmas || !clipMidi)
                throw new Exception("Missing required desktop/orbbec asset!");

            // =========================================================================
            // 1. UPGRADE WORKSTATION (Desk Interaction)
            // =========================================================================
            var deskGo = GameObject.Find("Desk Interaction");
            if (!deskGo) throw new Exception("Desk Interaction not found in scene!");

            var oldWs = deskGo.GetComponent<Langley.Workstation>();
            var ws = deskGo.GetComponent<UnifiedWorkstation>();
            if (!ws)
            {
                ws = deskGo.AddUdonSharpComponent<UnifiedWorkstation>();
                if (oldWs)
                {
                    ws.rig = oldWs.rig;
                    ws.parts = oldWs.parts;
                    ws.keys = oldWs.keys;
                    ws.keyboardLead = oldWs.keyboardLead;
                    ws.mouseLead = oldWs.mouseLead;
                    ws.rigAnimator = oldWs.rigAnimator;
                    ws.keyAnimator = oldWs.keyAnimator;
                    ws.mouseAnchor = oldWs.mouseAnchor;
                    ws.stylusAnchor = oldWs.stylusAnchor;
                    ws.ballAnchor = oldWs.ballAnchor;
                    ws.mouseConstraint = oldWs.mouseConstraint;
                    ws.stylusConstraint = oldWs.stylusConstraint;
                    ws.ballConstraint = oldWs.ballConstraint;
                    ws.display = oldWs.display;
                    ws.videoScreen = oldWs.videoScreen;
                    ws.videoUI = oldWs.videoUI;
                    ws.videoControls = oldWs.videoControls;
                    ws.videoPlayer = oldWs.videoPlayer;
                    ws.power = oldWs.power;
                    ws.pads = oldWs.pads;
                    ws.canvas = oldWs.canvas;
                    ws.panel = oldWs.panel;
                    ws.mouse = oldWs.mouse;
                    ws.stylus = oldWs.stylus;
                    ws.ball = oldWs.ball;
                    ws.sphere = oldWs.sphere;
                    ws.midiHit = oldWs.midiHit;
                    ws.tabletHit = oldWs.tabletHit;
                    ws.keyHits = oldWs.keyHits;
                    ws.voices = oldWs.voices;
                    ws.ink = oldWs.ink;
                    DestroyUdonWithBacking(oldWs);
                }
            }

            // 1A. Assign unified Workstation shader material + 7 page textures
            ws.pages = new Texture[] { texDesktop, texDesktop, texDesktop, texMusic, texAffinity, texBlender, texFL };
            string lcdMatPath = $"{MaterialsDir}/Unified_WorkstationLCD.mat";
            var lcdMat = AssetDatabase.LoadAssetAtPath<Material>(lcdMatPath);
            var wsShader = Shader.Find("Langley/WorkstationUnified");
            if (!wsShader) throw new Exception("Shader Langley/WorkstationUnified not found!");
            if (!lcdMat)
            {
                lcdMat = new Material(wsShader) { name = "Unified_WorkstationLCD" };
                AssetDatabase.CreateAsset(lcdMat, lcdMatPath);
            }
            lcdMat.shader = wsShader;
            lcdMat.SetTexture("_MainTex", texDesktop);
            lcdMat.SetFloat("_Mode", 1f);
            lcdMat.SetVector("_Orbit", new Vector4(0.48f, -0.65f, 0f, 0f));
            lcdMat.SetFloat("_Note", -1f);
            lcdMat.SetVector("_NoteMask", new Vector4(0f, 0f, 0f, -1f));
            lcdMat.SetVector("_MusicState", new Vector4(0f, clipRimmas.length, 0f, 0f));
            EditorUtility.SetDirty(lcdMat);
            if (ws.display)
            {
                ws.display.sharedMaterial = lcdMat;
                // Ensure display quad sits cleanly in front of upgraded v05_ASUS_VG279Q3A screen mesh across full width!
                var asusGo = GameObject.Find("v05_ASUS_VG279Q3A");
                if (asusGo && ws.panel)
                {
                    // Find max local Z of v05_ASUS_VG279Q3A vertices across the entire screen & front bezel (|lx| < 0.305, |ly| < 0.175)
                    float maxPanelZ = -1f;
                    foreach (var mf in asusGo.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mr = mf.GetComponent<Renderer>();
                        if (!mr || !mr.enabled || !mf.sharedMesh) continue;
                        var verts = mf.sharedMesh.vertices;
                        for (int vi = 0; vi < verts.Length; vi++)
                        {
                            Vector3 wp = mf.transform.TransformPoint(verts[vi]);
                            Vector3 lp = ws.panel.InverseTransformPoint(wp);
                            if (Mathf.Abs(lp.x) < 0.306f && Mathf.Abs(lp.y) < 0.176f && lp.z > maxPanelZ && lp.z < 0.08f)
                                maxPanelZ = lp.z;
                        }
                    }
                    // Measure actual ws.display mesh vertex minZ in ws.panel local space
                    float dispVertMinZ = float.MaxValue;
                    var dmf = ws.display.GetComponent<MeshFilter>();
                    if (dmf && dmf.sharedMesh)
                    {
                        foreach (var v in dmf.sharedMesh.vertices)
                        {
                            float lz = ws.panel.InverseTransformPoint(ws.display.transform.TransformPoint(v)).z;
                            if (lz < dispVertMinZ) dispVertMinZ = lz;
                        }
                    }
                    float desiredMinZ = maxPanelZ + 0.0015f;
                    float dz = desiredMinZ - dispVertMinZ;
                    if (Mathf.Abs(dz) > 0.0002f && maxPanelZ > -0.5f && dispVertMinZ < 1f)
                    {
                        ws.display.transform.position += ws.panel.forward * dz;
                        ws.panel.position += ws.panel.forward * dz;
                        Debug.Log($"[LangleyDesktopSetup] MONITOR_Z_ALIGNED maxPanelZ={maxPanelZ:F5} dispVertMinZ={dispVertMinZ:F5} shiftedForward={dz:F5}");
                    }
                    else
                    {
                        Debug.Log($"[LangleyDesktopSetup] MONITOR_Z_OK maxPanelZ={maxPanelZ:F5} dispVertMinZ={dispVertMinZ:F5}");
                    }
                }
            }

            // 1B. Crisp dark ink material for Affinity white canvas
            string inkMatPath = $"{MaterialsDir}/Unified_TabletInk.mat";
            var inkMat = AssetDatabase.LoadAssetAtPath<Material>(inkMatPath);
            if (!inkMat)
            {
                inkMat = new Material(Shader.Find("Unlit/Color")) { name = "Unified_TabletInk" };
                AssetDatabase.CreateAsset(inkMat, inkMatPath);
            }
            inkMat.color = new Color(0.08f, 0.10f, 0.14f, 1f);
            EditorUtility.SetDirty(inkMat);
            if (ws.ink != null)
            {
                foreach (var lr in ws.ink)
                {
                    if (!lr) continue;
                    lr.sharedMaterial = inkMat;
                    lr.widthMultiplier = 0.0028f;
                }
            }

            // 1C. Music Player AudioSource (Rimmas.ogg) + Play/Pause Hitbox on lower screen bar
            var musicAudT = ws.panel.Find("MusicAudio");
            if (!musicAudT)
            {
                musicAudT = new GameObject("MusicAudio").transform;
                musicAudT.SetParent(ws.panel, false);
                musicAudT.localPosition = Vector3.zero;
            }
            var musicSrc = musicAudT.GetComponent<AudioSource>();
            if (!musicSrc) musicSrc = musicAudT.gameObject.AddComponent<AudioSource>();
            musicSrc.playOnAwake = false;
            musicSrc.loop = true;
            musicSrc.clip = clipRimmas;
            musicSrc.spatialBlend = 1f;
            musicSrc.minDistance = 1.2f;
            musicSrc.maxDistance = 6.5f;
            musicSrc.rolloffMode = AudioRolloffMode.Linear;
            musicSrc.volume = 0.48f;
            ws.musicSource = musicSrc;

            var musicBtnT = ws.panel.Find("MusicPlayPause");
            if (!musicBtnT)
            {
                musicBtnT = new GameObject("MusicPlayPause").transform;
                musicBtnT.SetParent(ws.panel, false);
            }
            musicBtnT.localPosition = new Vector3(0f, -0.140f, 0.004f);
            musicBtnT.localRotation = Quaternion.identity;
            var musicBox = musicBtnT.GetComponent<BoxCollider>();
            if (!musicBox) musicBox = musicBtnT.gameObject.AddComponent<BoxCollider>();
            musicBox.center = Vector3.zero;
            musicBox.size = new Vector3(0.24f, 0.052f, 0.016f);
            musicBox.enabled = false;
            var musicBtnIn = musicBtnT.GetComponent<UnifiedDeskInput>();
            if (!musicBtnIn) musicBtnIn = musicBtnT.gameObject.AddUdonSharpComponent<UnifiedDeskInput>();
            musicBtnIn.desk = ws;
            musicBtnIn.action = 7;
            var musicBtnBacking = UdonSharpEditorUtility.GetBackingUdonBehaviour(musicBtnIn);
            if (musicBtnBacking) { musicBtnBacking.interactText = "播放 / 暂停"; musicBtnBacking.proximity = 1.8f; }
            SyncUdon(musicBtnIn);
            ws.musicToggleHit = musicBox;

            // 1D. Upgrade MIDI Polyphonic Voices to 8 voices using MidiHandPan_F4.wav (baseKey = 17 = F4)
            ws.midiBaseKey = 17;
            var voiceList = new AudioSource[8];
            for (int i = 0; i < 8; i++)
            {
                var vt = ws.panel.Find("Voice " + i);
                if (!vt)
                {
                    vt = new GameObject("Voice " + i).transform;
                    vt.SetParent(ws.panel, false);
                    vt.localPosition = Vector3.zero;
                }
                var a = vt.GetComponent<AudioSource>();
                if (!a) a = vt.gameObject.AddComponent<AudioSource>();
                a.playOnAwake = false;
                a.loop = false;
                a.clip = clipMidi;
                a.spatialBlend = 1f;
                a.minDistance = 1.0f;
                a.maxDistance = 5.5f;
                a.rolloffMode = AudioRolloffMode.Linear;
                a.volume = 0.72f;
                voiceList[i] = a;
            }
            ws.voices = voiceList;

            // 1E. Upgrade ALL DeskInput -> UnifiedDeskInput & DeskGrip -> UnifiedDeskGrip
            foreach (var oldIn in deskGo.GetComponentsInChildren<Langley.DeskInput>(true))
            {
                var go = oldIn.gameObject;
                int act = oldIn.action;
                var oldBacking = UdonSharpEditorUtility.GetBackingUdonBehaviour(oldIn);
                string hint = oldBacking ? oldBacking.interactText : go.name;
                float prox = oldBacking ? oldBacking.proximity : 1.8f;
                DestroyUdonWithBacking(oldIn);

                var newIn = go.GetComponent<UnifiedDeskInput>();
                if (!newIn) newIn = go.AddUdonSharpComponent<UnifiedDeskInput>();
                newIn.desk = ws;
                newIn.action = act;
                var newBacking = UdonSharpEditorUtility.GetBackingUdonBehaviour(newIn);
                if (newBacking) { newBacking.interactText = hint; newBacking.proximity = prox; }
                SyncUdon(newIn);
            }
            // Ensure existing UnifiedDeskInput also point to ws
            foreach (var udi in deskGo.GetComponentsInChildren<UnifiedDeskInput>(true))
            {
                udi.desk = ws;
                SyncUdon(udi);
            }

            foreach (var oldGrip in deskGo.GetComponentsInChildren<Langley.DeskGrip>(true))
            {
                var go = oldGrip.gameObject;
                int dev = oldGrip.device;
                DestroyUdonWithBacking(oldGrip);

                var newGrip = go.GetComponent<UnifiedDeskGrip>();
                if (!newGrip) newGrip = go.AddUdonSharpComponent<UnifiedDeskGrip>();
                newGrip.desk = ws;
                newGrip.device = dev;
                SyncUdon(newGrip);
            }
            foreach (var udg in deskGo.GetComponentsInChildren<UnifiedDeskGrip>(true))
            {
                udg.desk = ws;
                SyncUdon(udg);
            }

            // 1F. Add Physical Collision Sensors + Exact Local Key AABBs for ALL 25 MIDI Keys (C3..C5)
            // Keep parent C3..C5 BoxCollider solid (isTrigger=false) so physical objects collide with keys AND
            // Rig.controller m_Enabled animation works identically!
            // Add child TouchSensor on Layer 2 (Ignore Raycast) with kinematic Rigidbody + BoxCollider(isTrigger=true)
            // so held VRC_Pickups & falling objects fire OnTriggerEnter without blocking VRChat Interact laser!
            if (ws.keyHits == null || ws.keyHits.Length != 25 || !ws.rig[5])
                throw new Exception("MiniLab 25 keyHits missing!");

            ws.keyTouchTriggers = new Collider[25];
            ws.keyLocalMin = new Vector3[25];
            ws.keyLocalMax = new Vector3[25];
            Transform kbdRoot = ws.rig[5];

            for (int k = 0; k < 25; k++)
            {
                var keyCol = ws.keyHits[k] as BoxCollider;
                if (!keyCol) throw new Exception($"Key {k} missing BoxCollider!");
                keyCol.isTrigger = false; // Solid collision!

                // Compute exact local AABB of this key inside MiniLab Pivot (rig[5]) space
                Vector3 c = keyCol.center;
                Vector3 h = keyCol.size * 0.5f;
                Vector3 mn = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
                Vector3 mx = new Vector3(float.MinValue, float.MinValue, float.MinValue);
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 wp = keyCol.transform.TransformPoint(c + new Vector3(h.x * sx, h.y * sy, h.z * sz));
                    Vector3 lp = kbdRoot.InverseTransformPoint(wp);
                    mn = Vector3.Min(mn, lp);
                    mx = Vector3.Max(mx, lp);
                }
                ws.keyLocalMin[k] = mn;
                ws.keyLocalMax[k] = mx;

                // Create/update TouchSensor child on Layer 2 (Ignore Raycast)
                var sensorT = keyCol.transform.Find("TouchSensor");
                if (!sensorT)
                {
                    sensorT = new GameObject("TouchSensor").transform;
                    sensorT.SetParent(keyCol.transform, false);
                }
                sensorT.localPosition = Vector3.zero;
                sensorT.localRotation = Quaternion.identity;
                sensorT.localScale = Vector3.one;
                sensorT.gameObject.layer = 2; // Ignore Raycast! Never blocks Interact()!

                var sBox = sensorT.GetComponent<BoxCollider>();
                if (!sBox) sBox = sensorT.gameObject.AddComponent<BoxCollider>();
                sBox.isTrigger = true;
                sBox.center = keyCol.center + new Vector3(0f, 0.0025f, 0f);
                sBox.size = keyCol.size + new Vector3(0.001f, 0.007f, 0.001f);
                sBox.enabled = false;

                var sRb = sensorT.GetComponent<Rigidbody>();
                if (!sRb) sRb = sensorT.gameObject.AddComponent<Rigidbody>();
                sRb.isKinematic = true;
                sRb.useGravity = false;

                var sensorUdon = sensorT.GetComponent<UnifiedMidiKeySensor>();
                if (!sensorUdon) sensorUdon = sensorT.gameObject.AddUdonSharpComponent<UnifiedMidiKeySensor>();
                sensorUdon.desk = ws;
                sensorUdon.keyIndex = k;
                sensorUdon.keyboardRoot = kbdRoot;
                SyncUdon(sensorUdon);

                ws.keyTouchTriggers[k] = sBox;
            }
            SyncUdon(ws);
            Debug.Log("[LangleyDesktopSetup] WORKSTATION_UPGRADED pages=7 voices=8 keySensors=25 music=Rimmas.ogg");

            // =========================================================================
            // 2. UPGRADE LAPTOP ORBBEC GEMINI 335 4-PANEL VIEWER (Color + Depth + Real IR Dots + Live IMU)
            // =========================================================================
            var nbGo = GameObject.Find("Notebook");
            var geminiGo = GameObject.Find("Gemini");
            if (!nbGo || !geminiGo) throw new Exception("Notebook or Gemini not found!");

            var rgbCamT = geminiGo.transform.Find("Gemini RGB");
            var rgbCam = rgbCamT ? rgbCamT.GetComponent<Camera>() : geminiGo.GetComponentInChildren<Camera>(true);
            if (!rgbCam) throw new Exception("Gemini RGB camera not found!");

            rgbCam.nearClipPlane = 0.08f;
            rgbCam.farClipPlane = 6.5f;
            rgbCam.fieldOfView = 64f;
            rgbCam.enabled = false;
            EditorUtility.SetDirty(rgbCam);
            if (PrefabUtility.IsPartOfPrefabInstance(rgbCam)) PrefabUtility.RecordPrefabInstancePropertyModifications(rgbCam);

            // Persist Depth RenderTexture (24-bit RawDepth, exact same trick as MovingDepth.renderTexture)
            string depthRtPath = $"{MaterialsDir}/GeminiDepth.renderTexture";
            var depthRt = AssetDatabase.LoadAssetAtPath<RenderTexture>(depthRtPath);
            if (!depthRt)
            {
                depthRt = new RenderTexture(new RenderTextureDescriptor(640, 360, RenderTextureFormat.Depth, 24)
                {
                    shadowSamplingMode = ShadowSamplingMode.RawDepth
                })
                {
                    name = "GeminiDepth",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                };
                AssetDatabase.CreateAsset(depthRt, depthRtPath);
            }

            // Create/update sibling Gemini Depth camera at exact same sensor pose
            var depthCamT = geminiGo.transform.Find("Gemini Depth");
            if (!depthCamT)
            {
                depthCamT = new GameObject("Gemini Depth").transform;
                depthCamT.SetParent(geminiGo.transform, false);
            }
            depthCamT.localPosition = rgbCam.transform.localPosition;
            depthCamT.localRotation = rgbCam.transform.localRotation;
            depthCamT.localScale = Vector3.one;
            var depthCam = depthCamT.GetComponent<Camera>();
            if (!depthCam) depthCam = depthCamT.gameObject.AddComponent<Camera>();
            depthCam.enabled = false;
            depthCam.nearClipPlane = rgbCam.nearClipPlane;
            depthCam.farClipPlane = rgbCam.farClipPlane;
            depthCam.fieldOfView = rgbCam.fieldOfView;
            depthCam.stereoTargetEye = StereoTargetEyeMask.None;
            depthCam.allowHDR = false;
            depthCam.allowMSAA = false;
            depthCam.useOcclusionCulling = false;
            depthCam.clearFlags = CameraClearFlags.SolidColor;
            depthCam.backgroundColor = Color.black;
            depthCam.cullingMask = rgbCam.cullingMask;
            depthCam.targetTexture = depthRt;
            EditorUtility.SetDirty(depthCam);

            // Create Unified_OrbbecViewer.mat
            string orbbecMatPath = $"{MaterialsDir}/Unified_OrbbecViewer.mat";
            var orbbecShader = Shader.Find("Langley/OrbbecViewer");
            if (!orbbecShader) throw new Exception("Shader Langley/OrbbecViewer not found!");
            var orbbecMat = AssetDatabase.LoadAssetAtPath<Material>(orbbecMatPath);
            if (!orbbecMat)
            {
                orbbecMat = new Material(orbbecShader) { name = "Unified_OrbbecViewer" };
                AssetDatabase.CreateAsset(orbbecMat, orbbecMatPath);
            }
            orbbecMat.shader = orbbecShader;
            orbbecMat.SetTexture("_Panel", texOrbbec);
            orbbecMat.SetTexture("_Live", rgbCam.targetTexture);
            orbbecMat.SetTexture("_LiveDepth", depthRt);
            orbbecMat.SetTexture("_IrDots", texIrDots);
            orbbecMat.SetFloat("_On", 0f);
            orbbecMat.SetVector("_CamClip", new Vector4(rgbCam.nearClipPlane, rgbCam.farClipPlane, 3.4f, 1.18f));
            orbbecMat.SetVector("_ImuAccel", new Vector4(-0.48f, -9.70f, -1.73f, 25.63f));
            orbbecMat.SetVector("_ImuGyro", new Vector4(0.004f, -0.004f, -0.007f, 0f));
            EditorUtility.SetDirty(orbbecMat);

            // Upgrade Notebook script: Equipment (mode==1) -> UnifiedOrbbecLaptop
            var oldEq = nbGo.GetComponent<Langley.Equipment>();
            var nbAnim = oldEq ? oldEq.animator : nbGo.GetComponent<Animator>();
            var nbLid = oldEq ? oldEq.part : nbGo.transform.Find("Lid");
            var nbScreen = oldEq ? oldEq.screen : nbGo.transform.Find("Lid/Part11")?.GetComponent<Renderer>();
            if (!nbScreen) throw new Exception("Notebook screen Part11 not found!");
            nbScreen.sharedMaterial = orbbecMat;
            // Ensure Notebook Part11 screen sits cleanly in front of upgraded m32 Lid bezel across top & bottom!
            if (nbLid)
            {
                var p10 = nbLid.Find("Part10");
                var p11Mf = nbScreen.GetComponent<MeshFilter>();
                if (p10 && p11Mf && p11Mf.sharedMesh && p11Mf.sharedMesh.normals.Length > 0)
                {
                    // Compute Part11 screen outward normal in nbLid local space
                    Vector3 nSum = Vector3.zero;
                    foreach (var n in p11Mf.sharedMesh.normals)
                        nSum += nbLid.InverseTransformDirection(nbScreen.transform.TransformDirection(n));
                    Vector3 lidOutN = nSum.normalized;
                    float scrMinD = float.MaxValue;
                    foreach (var v in p11Mf.sharedMesh.vertices)
                    {
                        float d = Vector3.Dot(nbLid.InverseTransformPoint(nbScreen.transform.TransformPoint(v)), lidOutN);
                        if (d < scrMinD) scrMinD = d;
                    }
                    float lidMaxD = -float.MaxValue;
                    foreach (var mf in p10.GetComponentsInChildren<MeshFilter>(true))
                    {
                        var mr = mf.GetComponent<Renderer>();
                        if (!mr || !mr.enabled || !mf.sharedMesh) continue;
                        foreach (var v in mf.sharedMesh.vertices)
                        {
                            float d = Vector3.Dot(nbLid.InverseTransformPoint(mf.transform.TransformPoint(v)), lidOutN);
                            if (d > lidMaxD) lidMaxD = d;
                        }
                    }
                    float shift = (lidMaxD + 0.0012f) - scrMinD;
                    if (Mathf.Abs(shift) > 0.0002f && lidMaxD > -1f)
                    {
                        nbScreen.transform.localPosition += lidOutN * shift;
                        Debug.Log($"[LangleyDesktopSetup] LAPTOP_SCREEN_ALIGNED lidOutN={lidOutN:F3} lidMaxD={lidMaxD:F5} scrMinD={scrMinD:F5} shift={shift:F5}");
                    }
                }
            }
            EditorUtility.SetDirty(nbScreen);
            if (PrefabUtility.IsPartOfPrefabInstance(nbScreen)) PrefabUtility.RecordPrefabInstancePropertyModifications(nbScreen);

            string nbHint = "打开或合上笔记本";
            float nbProx = 1.65f;
            if (oldEq)
            {
                var oldBacking = UdonSharpEditorUtility.GetBackingUdonBehaviour(oldEq);
                if (oldBacking) { nbHint = oldBacking.interactText; nbProx = oldBacking.proximity; }
                DestroyUdonWithBacking(oldEq);
            }

            var laptop = nbGo.GetComponent<UnifiedOrbbecLaptop>();
            if (!laptop) laptop = nbGo.AddUdonSharpComponent<UnifiedOrbbecLaptop>();
            laptop.animator = nbAnim;
            laptop.lidPivot = nbLid;
            laptop.rgbCamera = rgbCam;
            laptop.depthCamera = depthCam;
            laptop.geminiSensor = rgbCam.transform;
            laptop.screen = nbScreen;
            var lapBacking = UdonSharpEditorUtility.GetBackingUdonBehaviour(laptop);
            if (lapBacking) { lapBacking.interactText = nbHint; lapBacking.proximity = nbProx; }
            SyncUdon(laptop);

            // Save scene & re-open from disk to verify all references persist!
            AssetDatabase.SaveAssets();
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene))
                throw new Exception("Failed to save " + ScenePath);

            // Reopen & verify
            var reopened = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            foreach (var ub in Object.FindObjectsOfType<UdonSharpBehaviour>(true))
                UdonSharpEditorUtility.CopyUdonToProxy(ub);
            var vWs = Object.FindObjectOfType<UnifiedWorkstation>(true);
            var vLap = Object.FindObjectOfType<UnifiedOrbbecLaptop>(true);
            if (!vWs || !vWs.musicSource || !vWs.musicToggleHit || vWs.voices.Length != 8 || vWs.keyTouchTriggers.Length != 25)
                throw new Exception("DISK_VERIFY_FAIL: UnifiedWorkstation");
            if (!vLap || !vLap.rgbCamera || !vLap.depthCamera || !vLap.geminiSensor || !vLap.screen)
                throw new Exception("DISK_VERIFY_FAIL: UnifiedOrbbecLaptop");

            int missingScripts = 0, errShaders = 0;
            foreach (var rgo in reopened.GetRootGameObjects())
            {
                foreach (var t in rgo.GetComponentsInChildren<Transform>(true))
                {
                    missingScripts += GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    var r = t.GetComponent<Renderer>();
                    if (r && r.enabled)
                        foreach (var m in r.sharedMaterials)
                            if (m && m.shader && ShaderUtil.ShaderHasError(m.shader))
                            {
                                errShaders++;
                                var msgs = ShaderUtil.GetShaderMessages(m.shader);
                                string detail = string.Join(" | ", msgs.Select(x => $"{x.severity}:L{x.line}:{x.message}"));
                                Debug.LogError($"[LangleyDesktopSetup] SHADER_ERROR obj={t.name} mat={m.name} shader={m.shader.name} msgs={detail}");
                            }
                }
            }
            Debug.Log($"[LangleyDesktopSetup] APPLY_AND_VERIFY_OK missingScripts={missingScripts} errShaders={errShaders}");

            // Render visual preview close-ups of EVERY interactive screen state!
            RenderScreenPreviews(vWs, vLap);
        }

        private static void Shot(Vector3 pos, Vector3 lookAt, float fov, string path, int w = 1280, int h = 720)
        {
            var go = new GameObject("_DesktopPreviewCam");
            var cam = go.AddComponent<Camera>();
            cam.transform.position = pos;
            cam.transform.LookAt(lookAt);
            cam.fieldOfView = fov;
            cam.nearClipPlane = 0.01f;
            cam.farClipPlane = 20f;
            cam.allowHDR = true;
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var prev = RenderTexture.active;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            File.WriteAllBytes(path, tex.EncodeToPNG());
            RenderTexture.active = prev;
            cam.targetTexture = null;
            RenderTexture.ReleaseTemporary(rt);
            Object.DestroyImmediate(tex);
            Object.DestroyImmediate(go);
        }

        private static void RenderScreenPreviews(UnifiedWorkstation ws, UnifiedOrbbecLaptop lap)
        {
            string outDir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ShotDir));
            Directory.CreateDirectory(outDir);

            // 1. Monitor close-up camera directly facing VG279Q3A panel
            Vector3 panelCenter = ws.panel.position;
            Vector3 monCamPos = panelCenter + ws.panel.forward * 0.56f;
            var lcdMat = ws.display.sharedMaterial;
            bool wasEnabled = ws.display.enabled;
            ws.display.enabled = true;

            // Shot 1: Music Player at t=82.5s (0:01:22 / 0:03:29 remaining, orange progress bar ~28%)
            lcdMat.SetTexture("_MainTex", ws.pages[3]);
            lcdMat.SetFloat("_Mode", 3f);
            lcdMat.SetVector("_MusicState", new Vector4(0f, 292f, 82.5f, 0f)); // paused preview at 1:22
            Shot(monCamPos, panelCenter, 40f, Path.Combine(outDir, "screen_music_paused.png"));
            lcdMat.SetVector("_MusicState", new Vector4(-82.5f, 292f, 82.5f, 1f)); // playing state (pause || bars)
            Shot(monCamPos, panelCenter, 40f, Path.Combine(outDir, "screen_music_playing.png"));

            // Shot 2: Affinity Drawing Tablet with test diagonal & curve stroke inside white canvas!
            lcdMat.SetTexture("_MainTex", ws.pages[4]);
            lcdMat.SetFloat("_Mode", 4f);
            ws.canvas.SetActive(true);
            var testLine = ws.ink[0];
            testLine.positionCount = 25;
            for (int i = 0; i < 25; i++)
            {
                float t = i / 24f;
                float x = Mathf.Lerp(-0.45f, 0.45f, t);
                float y = Mathf.Sin(t * Mathf.PI * 2f) * 0.35f;
                Vector3 wp = ws.panel.TransformPoint(new Vector3(
                    (0.0638f - 0.495f * x) * 0.5976f,
                    (0.735f * y - 0.0468f) * 0.33615f,
                    0.0018f));
                testLine.SetPosition(i, wp);
            }
            Shot(monCamPos, panelCenter, 40f, Path.Combine(outDir, "screen_affinity_stroke.png"));
            testLine.positionCount = 0;
            ws.canvas.SetActive(false);

            // Shot 3: FL Studio + Pianoteq 9 Std with C4-E4-G4-C#4 chord pressed + VU meter active!
            // Keys: C3(0), F#3(6), C4(12), C#4(13), E4(16), G4(19), C5(24)
            int lo = (1 << 0) | (1 << 6) | (1 << 12) | (1 << 13);
            int hi = (1 << (16 - 16)) | (1 << (19 - 16)) | (1 << (24 - 16));
            lcdMat.SetTexture("_MainTex", ws.pages[6]);
            lcdMat.SetFloat("_Mode", 6f);
            lcdMat.SetVector("_NoteMask", new Vector4(lo, hi, 0.76f, 19f));
            Shot(monCamPos, panelCenter, 40f, Path.Combine(outDir, "screen_fl_pianoteq_chord.png"));

            // Restore monitor default off state
            lcdMat.SetTexture("_MainTex", ws.pages[1]);
            lcdMat.SetFloat("_Mode", 1f);
            lcdMat.SetVector("_NoteMask", new Vector4(0f, 0f, 0f, -1f));
            lcdMat.SetVector("_MusicState", new Vector4(0f, 292f, 0f, 0f));
            ws.display.enabled = wasEnabled;

            // Shot 4: Laptop Orbbec Gemini 335 4-Panel Viewer (open lid, render RGB + Depth live, inspect all 4 panels!)
            Quaternion savedLid = lap.lidPivot.localRotation;
            lap.lidPivot.localRotation = Quaternion.Euler(108f, 0f, 0f);
            lap.rgbCamera.Render();
            lap.depthCamera.Render();
            var oMat = lap.screen.sharedMaterial;
            oMat.SetFloat("_On", 1f);
            Vector3 gAcc = lap.geminiSensor.InverseTransformDirection(Vector3.down * 9.81f);
            oMat.SetVector("_ImuAccel", new Vector4(gAcc.x, gAcc.y, gAcc.z, 25.63f));
            oMat.SetVector("_ImuGyro", new Vector4(0.012f, -0.008f, 0.005f, 1.0f));
            var sb = lap.screen.bounds;
            Vector3 screenCenter = sb.center;
            // Camera directly in front of the open laptop screen (matching AssemblySystems unobstructed angle, closer for crisp inspection)
            Shot(new Vector3(0.86f, 0.36f, 2.18f), screenCenter, 34f, Path.Combine(outDir, "screen_orbbec_4panel.png"));
            // Restore laptop closed state
            oMat.SetFloat("_On", 0f);
            lap.lidPivot.localRotation = savedLid;

            Debug.Log("[LangleyDesktopSetup] SCREEN_PREVIEWS_SAVED=5 in " + outDir);
        }
    }
}
