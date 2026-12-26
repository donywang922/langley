using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Unified workstation controller:
    /// - Page 0: Standby (off)
    /// - Page 1: Desktop (DisplayDesktop.png)
    /// - Page 2: YamaStream Video Player
    /// - Page 3: Music Player (Rimmas.ogg + live shader progress bar & elapsed/remaining time + play/pause)
    /// - Page 4: Drawing Tablet (Affinity canvas + exact stylus stroke mapping)
    /// - Page 5: Trackball (Blender live 3D rotating cube)
    /// - Page 6: MIDI Keyboard (FL Studio + Pianoteq 9 Std polyphonic key highlights, VU meter, F4 Hand Pan sample,
    ///           trigger Interact + physical object collision + VR fingertip/hand direct touch!)
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedWorkstation : UdonSharpBehaviour
    {
        public Transform[] rig, parts, keys;
        public Langley.FlexLead keyboardLead, mouseLead;
        public Animator rigAnimator, keyAnimator;
        public Transform mouseAnchor, stylusAnchor, ballAnchor;
        public ParentConstraint mouseConstraint, stylusConstraint;
        public PositionConstraint ballConstraint;
        public Renderer display, videoScreen;
        public GameObject videoUI;
        public GameObject musicUI;
        public Animator videoControls;
        public Yamadev.YamaStream.Controller videoPlayer;
        public BoxCollider power;
        public BoxCollider musicToggleHit;
        public Texture[] pages;
        public GameObject pads, canvas;
        public Renderer padRenderer;
        public Transform panel;
        public VRC_Pickup mouse, stylus, ball;
        public Rigidbody sphere;
        public BoxCollider midiHit, tabletHit;
        public Collider[] keyHits;
        public Collider[] keyTouchTriggers;
        public Vector3[] keyLocalMin;
        public Vector3[] keyLocalMax;
        public AudioSource[] voices;
        public AudioSource musicSource;
        public int midiBaseKey = 17; // F4 (MIDI 65) on C3..C5 25-key layout
        public LineRenderer[] ink;
        [HideInInspector] public bool drawing;

        private int screenLight;
        private Material lcd;
        private MaterialPropertyBlock padMpb;
        private int page, currentLine = -1, voice;
        private float poweredAt;
        private bool movingLeads, pending;
        private bool holdingMouse, holdingPen, loose, writing;
        private Vector3 lastPoint;
        private Vector2 lastRub;
        private int contact;
        private Vector4 orbit = new Vector4(0.48f, -0.65f, 0f, 0f);

        // Music player state
        private bool musicPlaying;
        private float musicPausedAt;
        private float musicDuration = 292f;

        // Polyphonic MIDI key highlight + VU meter + VR finger collision state
        private float[] keyGlow;
        private float[] keyCooldown;
        private bool[] vrKeyTouched;
        private float vuLevel;
        private int lastKeyPlayed = -1;
        private float lastStepTime;
        private Vector3[] fingerProbes;

        private void Queue()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_AdvanceDesk), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        private void TrackLeads(bool movingNow)
        {
            if (movingLeads == movingNow) return;
            movingLeads = movingNow;
            if (movingNow)
            {
                if (keyboardLead) keyboardLead.Begin();
                if (mouseLead) mouseLead.Begin();
            }
            else
            {
                if (keyboardLead) keyboardLead.End();
                if (!holdingMouse && mouseLead) mouseLead.End();
            }
        }

        private void Start()
        {
            screenLight = VRCShader.PropertyToID("_UdonLangleyScreen");
            VRCShader.SetGlobalVector(screenLight, Vector4.zero);
            for (int i = 0; i < rig.Length; i++)
                if (parts[i] && rig[i]) parts[i].SetParent(rig[i], true);
            if (sphere) sphere.interpolation = RigidbodyInterpolation.None;
            if (display) lcd = display.material;
            if (mouseConstraint) mouseConstraint.constraintActive = true;
            if (stylusConstraint) stylusConstraint.constraintActive = true;
            if (ballConstraint) ballConstraint.constraintActive = true;
            if (rigAnimator) rigAnimator.SetInteger("Target", 0);
            if (stylus) stylus.pickupable = false;
            if (ball) ball.pickupable = false;
            if (musicToggleHit) musicToggleHit.enabled = false;
            if (musicUI) musicUI.SetActive(false);
            if (power)
            {
                // Power switch permanently fixed to the bottom bezel strip (never covers the screen)
                power.center = new Vector3(0f, -0.18f, 0f);
                power.size = new Vector3(0.597f, 0.026f, 0.016f);
            }
            if (musicSource && musicSource.clip) musicDuration = musicSource.clip.length;

            keyGlow = new float[25];
            keyCooldown = new float[25];
            vrKeyTouched = new bool[25];
            fingerProbes = new Vector3[8];
            SetKeyTouchTriggers(false);
            SetPadsLit(false);
            lastStepTime = Time.time;
            PushMusicState();
            PushMidiVisuals();
        }

        private void SetPadsLit(bool lit)
        {
            if (pads) pads.SetActive(lit);
            if (padRenderer)
            {
                if (padMpb == null) padMpb = new MaterialPropertyBlock();
                padRenderer.GetPropertyBlock(padMpb);
                padMpb.SetColor("_EmissionColor", lit ? new Color(1.45f, 1.45f, 1.45f, 1f) : Color.black);
                padRenderer.SetPropertyBlock(padMpb);
            }
        }

        private void SetKeyTouchTriggers(bool enabledNow)
        {
            if (keyTouchTriggers == null) return;
            for (int i = 0; i < keyTouchTriggers.Length; i++)
                if (keyTouchTriggers[i] && keyTouchTriggers[i].enabled != enabledNow)
                    keyTouchTriggers[i].enabled = enabledNow;
        }

        private void PushMusicState()
        {
            if (!lcd) return;
            float dur = musicSource && musicSource.clip ? musicSource.clip.length : musicDuration;
            float cur = musicSource ? musicSource.time : musicPausedAt;
            float startT = Time.time - cur;
            lcd.SetVector("_MusicState", new Vector4(startT, dur, musicPausedAt, musicPlaying ? 1f : 0f));
        }

        private void PushMidiVisuals()
        {
            if (!lcd) return;
            int lo = 0;
            int hi = 0;
            for (int i = 0; i < 25; i++)
            {
                if (keyGlow != null && keyGlow[i] > 0f)
                {
                    if (i < 16) lo |= (1 << i);
                    else hi |= (1 << (i - 16));
                }
            }
            lcd.SetVector("_NoteMask", new Vector4((float)lo, (float)hi, vuLevel, (float)lastKeyPlayed));
            lcd.SetFloat("_Note", (lo == 0 && hi == 0) ? -1f : (float)lastKeyPlayed);
        }

        private bool IsSettled(int target)
        {
            if (!rigAnimator) return true;
            if (rigAnimator.IsInTransition(0)) return false;
            var st = rigAnimator.GetCurrentAnimatorStateInfo(0);
            if (target == 0) return st.IsName("Home");
            if (target == 4) return st.IsName("Ready4");
            if (target == 5) return st.IsName("Ready5");
            if (target == 6) return st.IsName("Ready6");
            return false;
        }

        public void SelectPage(int id)
        {
            if (id == 0) id = page == 0 ? 1 : 0;
            else if (id == page && id >= 4) id = 1;
            if (id == page) return;

            if (page == 3)
            {
                if (musicSource && musicSource.isPlaying)
                {
                    musicPausedAt = musicSource.time;
                    musicSource.Pause();
                }
                musicPlaying = false;
                if (musicToggleHit) musicToggleHit.enabled = false;
            }
            if (page == 4)
            {
                if (stylus && stylus.IsHeld) stylus.Drop();
                holdingPen = drawing = writing = false;
                if (stylusConstraint) stylusConstraint.constraintActive = true;
                if (stylusAnchor && rig[6]) rig[6].SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
            }
            if (page == 5)
            {
                if (ball && ball.IsHeld) ball.Drop();
                loose = false;
                contact = 0;
                if (sphere)
                {
                    if (!sphere.isKinematic)
                    {
                        sphere.velocity = Vector3.zero;
                        sphere.angularVelocity = Vector3.zero;
                    }
                    sphere.interpolation = RigidbodyInterpolation.None;
                    sphere.isKinematic = true;
                    sphere.useGravity = false;
                }
                if (ball) ball.transform.rotation = Quaternion.identity;
                if (ballConstraint) ballConstraint.constraintActive = true;
                if (ballAnchor)
                {
                    if (sphere) sphere.position = ballAnchor.position;
                    if (rig[7]) rig[7].position = ballAnchor.position;
                }
            }
            if (page == 6)
            {
                if (voices != null)
                    for (int i = 0; i < voices.Length; i++)
                        if (voices[i]) voices[i].Stop();
                if (keyGlow != null)
                    for (int i = 0; i < keyGlow.Length; i++) { keyGlow[i] = 0f; vrKeyTouched[i] = false; }
                vuLevel = 0f;
                lastKeyPlayed = -1;
                SetKeyTouchTriggers(false);
                PushMidiVisuals();
            }

            if (page == 0) poweredAt = Time.time;
            page = id;
            int target = page >= 4 ? page : 0;
            if (rigAnimator) rigAnimator.SetInteger("Target", target);
            if (stylus) stylus.pickupable = false;
            if (ball) ball.pickupable = false;
            Queue();

            bool video = page == 2;
            if (videoScreen && videoScreen.enabled && !video && videoPlayer) videoPlayer.Stopped = true;
            if (videoScreen) videoScreen.enabled = video;
            if (videoUI) videoUI.SetActive(video);
            if (video && videoControls) videoControls.Play("ToggleUI.UIOn", 0, 1f);
            if (display) display.enabled = page != 0 && !video;

            // Power switch always stays at the bottom bezel strip (like video player toggle), never covering screen
            if (power)
            {
                power.center = new Vector3(0f, -0.18f, 0f);
                power.size = new Vector3(0.597f, 0.026f, 0.016f);
            }
            if (musicToggleHit) musicToggleHit.enabled = false;
            if (musicUI) musicUI.SetActive(page == 3);

            // Auto-start Rimmas when entering Music Player (Page 3)
            if (page == 3 && musicSource && musicSource.clip)
            {
                musicSource.time = Mathf.Clamp(musicPausedAt, 0f, Mathf.Max(0.1f, musicSource.clip.length - 0.1f));
                musicSource.Play();
                musicPlaying = true;
            }

            VRCShader.SetGlobalVector(screenLight, page == 0 ? Vector4.zero :
                new Vector4(poweredAt, page == 4 ? 1f : page == 3 ? 0.62f : page == 6 ? 0.38f : 0.52f, 1f, 0f));
            if (canvas) canvas.SetActive(page == 4);
            SetPadsLit(page == 6);
            if (lcd)
            {
                lcd.SetFloat("_Mode", page);
                if (pages != null && page >= 0 && page < pages.Length && pages[page])
                    lcd.SetTexture("_MainTex", pages[page]);
            }
            PushMusicState();
            PushMidiVisuals();
        }

        public void ToggleMusic()
        {
            if (page != 3 || !musicSource || !musicSource.clip) return;
            if (musicPlaying)
            {
                musicPausedAt = musicSource.time;
                musicSource.Pause();
                musicPlaying = false;
            }
            else
            {
                musicSource.time = Mathf.Clamp(musicPausedAt, 0f, Mathf.Max(0.1f, musicSource.clip.length - 0.1f));
                musicSource.Play();
                musicPlaying = true;
            }
            PushMusicState();
        }

        public void SeekMusic(float normalized)
        {
            if (!musicSource || !musicSource.clip) return;
            float dur = Mathf.Max(0.1f, musicSource.clip.length);
            float t = Mathf.Clamp(normalized, 0f, 0.998f) * dur;
            musicPausedAt = t;
            musicSource.time = t;
            PushMusicState();
        }

        public float GetMusicTime()
        {
            if (!musicSource) return musicPausedAt;
            return musicPlaying ? musicSource.time : musicPausedAt;
        }

        public float GetMusicDuration()
        {
            return (musicSource && musicSource.clip) ? musicSource.clip.length : musicDuration;
        }

        public bool IsMusicPlaying()
        {
            return musicPlaying;
        }

        public void Lift(int id)
        {
            if (id == 1)
            {
                holdingMouse = true;
                if (mouseConstraint) mouseConstraint.constraintActive = false;
                if (mouseLead) mouseLead.Begin();
                SelectPage(1);
            }
            if (id == 4)
            {
                holdingPen = true;
                if (stylusConstraint) stylusConstraint.constraintActive = false;
                Queue();
            }
            if (id == 5)
            {
                loose = true;
                contact = 0;
                if (ballConstraint) ballConstraint.constraintActive = false;
                if (sphere)
                {
                    sphere.isKinematic = !(ball && ball.IsHeld);
                    sphere.useGravity = false;
                }
            }
        }

        public void Release(int id)
        {
            if (id == 1)
            {
                holdingMouse = false;
                if (mouseConstraint) mouseConstraint.constraintActive = true;
                if (mouseAnchor && rig[1]) rig[1].SetPositionAndRotation(mouseAnchor.position, mouseAnchor.rotation);
                if (!movingLeads && mouseLead) mouseLead.End();
            }
            if (id == 4)
            {
                holdingPen = drawing = writing = false;
                if (stylusConstraint) stylusConstraint.constraintActive = true;
                if (stylusAnchor && rig[6]) rig[6].SetPositionAndRotation(stylusAnchor.position, stylusAnchor.rotation);
            }
            if (id == 5 && page == 5 && sphere)
            {
                sphere.interpolation = RigidbodyInterpolation.Interpolate;
                sphere.isKinematic = false;
                sphere.useGravity = true;
            }
        }

        public void PlayKey(int key)
        {
            TriggerMidiKey(key, 0.03f);
        }

        public void PlayKeyFromCollision(int key)
        {
            TriggerMidiKey(key, 0.085f);
        }

        private void TriggerMidiKey(int key, float minCooldown)
        {
            if (key < 0 || key >= 25) return;
            if (page != 6 || !IsSettled(6)) return;
            float now = Time.time;
            if (keyCooldown != null && now - keyCooldown[key] < minCooldown) return;
            if (keyCooldown != null) keyCooldown[key] = now;

            if (keyAnimator) keyAnimator.Play("Press", key, 0f);
            if (voices != null && voices.Length > 0)
            {
                var source = voices[voice];
                if (source)
                {
                    source.Stop();
                    source.pitch = Mathf.Pow(2f, (key - midiBaseKey) / 12f);
                    source.Play();
                }
                voice = (voice + 1) % voices.Length;
            }
            if (keyGlow != null) keyGlow[key] = 0.28f;
            vuLevel = Mathf.Clamp01(vuLevel * 0.45f + 0.84f);
            lastKeyPlayed = key;
            PushMidiVisuals();
            Queue();
        }

        private void Write()
        {
            if (!drawing) { writing = false; return; }
            var player = Networking.LocalPlayer;
            Vector3 point = stylus.transform.position - stylus.transform.right * 0.07165f;
            if (Utilities.IsValid(player) && !player.IsUserInVR())
            {
                var look = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 ray = look.rotation * Vector3.forward;
                if (ray.y >= -0.001f) { writing = false; return; }
                point = look.position + ray * ((0.743f - look.position.y) / ray.y);
            }
            point -= rig[3].position + new Vector3(0f, 0.01f, 0.016f);
            float x = -point.x / 0.152f;
            float y = -point.z / 0.095f;
            if (Mathf.Abs(x) > 0.5f || Mathf.Abs(y) > 0.5f || Mathf.Abs(point.y) > 0.024f)
            {
                writing = false;
                return;
            }
            Stroke(x, y);
        }

        // Mapped exactly to DisplayAffinity.png white canvas: u in [0.1887, 0.6837], v in [0.0857, 0.8207]
        public void Stroke(float x, float y)
        {
            if (!panel || ink == null || ink.Length == 0) return;
            Vector3 p = panel.TransformPoint(new Vector3(
                (0.0638f - 0.495f * x) * 0.5976f,
                (0.735f * y - 0.0468f) * 0.33615f,
                0.0018f));
            if (writing && (p - lastPoint).sqrMagnitude < 0.000002f) return;
            if (!writing || ink[currentLine].positionCount >= 512)
            {
                currentLine = (currentLine + 1) % ink.Length;
                ink[currentLine].positionCount = 1;
                ink[currentLine].SetPosition(0, writing ? lastPoint : p + Vector3.up * 0.00025f);
            }
            var line = ink[currentLine];
            int n = line.positionCount;
            line.positionCount = n + 1;
            line.SetPosition(n, p);
            writing = true;
            lastPoint = p;
        }

        private void Rub()
        {
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player)) return;
            Vector3 center = ball.transform.position;
            Vector3 d;
            int hand = 1;
            if (player.IsUserInVR())
            {
                d = player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position - center;
                Vector3 left = player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position - center;
                if (left.sqrMagnitude < d.sqrMagnitude) { hand = 2; d = left; }
                if (d.sqrMagnitude > 0.0081f) { contact = 0; return; }
            }
            else
            {
                var head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);
                Vector3 aim = head.rotation * Vector3.forward;
                if (aim.y >= -0.001f) { contact = 0; return; }
                d = head.position + aim * ((center.y - head.position.y) / aim.y) - center;
                if (d.sqrMagnitude > 0.0025f) { contact = 0; return; }
            }
            Vector2 now = new Vector2(d.z, d.x);
            if (contact == hand) Spin(now - lastRub);
            lastRub = now;
            contact = hand;
        }

        public void Spin(Vector2 delta)
        {
            orbit.x += delta.x * 32f;
            orbit.y += delta.y * 32f;
            if (lcd) lcd.SetVector("_Orbit", orbit);
            if (ball) ball.transform.Rotate(delta.x * 1833f, 0f, -delta.y * 1833f, Space.World);
        }

        private void CheckVrMidiFingers()
        {
            if (keyLocalMin == null || keyLocalMax == null || keyLocalMin.Length < 25 || !rig[5]) return;
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player) || !player.IsUserInVR()) return;

            Transform kbd = rig[5];
            // Quick coarse proximity check against MiniLab center
            Vector3 rh = player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position;
            Vector3 lh = player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position;
            if ((rh - kbd.position).sqrMagnitude > 0.36f && (lh - kbd.position).sqrMagnitude > 0.36f)
            {
                for (int i = 0; i < 25; i++) vrKeyTouched[i] = false;
                return;
            }

            // Collect valid fingertip bone positions (fall back to hand tracking if avatar lacks distal bones)
            int pCount = 0;
            Vector3 bp;
            bp = player.GetBonePosition(HumanBodyBones.LeftIndexDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightIndexDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftMiddleDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightMiddleDistal);if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftThumbDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightThumbDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftRingDistal);   if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightRingDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = kbd.InverseTransformPoint(bp);
            if (pCount == 0)
            {
                fingerProbes[0] = kbd.InverseTransformPoint(lh);
                fingerProbes[1] = kbd.InverseTransformPoint(rh);
                pCount = 2;
            }

            const float padXZ = 0.005f;
            const float padY = 0.012f;
            for (int k = 0; k < 25; k++)
            {
                Vector3 mn = keyLocalMin[k];
                Vector3 mx = keyLocalMax[k];
                bool hitNow = false;
                for (int p = 0; p < pCount; p++)
                {
                    Vector3 q = fingerProbes[p];
                    if (q.x >= mn.x - padXZ && q.x <= mx.x + padXZ &&
                        q.y >= mn.y - padY  && q.y <= mx.y + padY  &&
                        q.z >= mn.z - padXZ && q.z <= mx.z + padXZ)
                    {
                        hitNow = true;
                        break;
                    }
                }
                if (hitNow && !vrKeyTouched[k])
                    PlayKeyFromCollision(k);
                vrKeyTouched[k] = hitNow;
            }
        }

        public void _AdvanceDesk()
        {
            pending = false;
            float dt = Mathf.Clamp(Time.time - lastStepTime, 0.001f, 0.1f);
            lastStepTime = Time.time;

            int target = page >= 4 ? page : 0;
            bool settled = IsSettled(target);
            TrackLeads(!settled);
            if (!loose && !settled && ballAnchor && sphere) sphere.position = ballAnchor.position;
            if (stylus) stylus.pickupable = settled && page == 4;
            if (ball) ball.pickupable = settled && page == 5;
            if (page == 4 && holdingPen) Write();
            if (page == 5 && settled && !loose) Rub();

            bool midiActive = false;
            if (page == 6)
            {
                SetKeyTouchTriggers(settled);
                if (settled) CheckVrMidiFingers();
                bool dirty = false;
                if (keyGlow != null)
                {
                    for (int i = 0; i < 25; i++)
                    {
                        if (keyGlow[i] > 0f)
                        {
                            keyGlow[i] = Mathf.Max(0f, keyGlow[i] - dt);
                            dirty = true;
                        }
                    }
                }
                if (vuLevel > 0.001f)
                {
                    vuLevel = Mathf.Max(0f, vuLevel - dt * 1.65f);
                    dirty = true;
                }
                if (dirty) PushMidiVisuals();
                midiActive = true;
            }

            if (!settled || midiActive || (page == 4 && holdingPen) || (page == 5 && !loose))
                Queue();
        }
    }
}
