using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Self-contained Arturia MiniLab 3 MIDI keyboard controller (Page 6):
    /// polyphonic voices, key press animation, pad/OLED glow, Pianoteq screen mask,
    /// physical trigger sensors, and VR fingertip touch detection.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedMidiKeyboard : UdonSharpBehaviour
    {
        public Transform keyboardPivot;
        public Animator keyAnimator;
        public GameObject pads;
        public Renderer padRenderer;
        public Renderer display;
        public Collider[] keyTouchTriggers;
        public Vector3[] keyLocalMin;
        public Vector3[] keyLocalMax;
        public AudioSource[] voices;
        public int midiBaseKey = 17; // F4 (MIDI 65)

        private Material lcd;
        private MaterialPropertyBlock padMpb;
        private float[] keyGlow;
        private float[] keyCooldown;
        private bool[] vrKeyTouched;
        private Vector3[] fingerProbes;
        private float vuLevel;
        private int lastKeyPlayed = -1;
        private int voice;
        private float lastStepTime;
        private bool modeActive, settled, pending;

        private void Start()
        {
            if (display) lcd = display.material;
            keyGlow = new float[25];
            keyCooldown = new float[25];
            vrKeyTouched = new bool[25];
            fingerProbes = new Vector3[8];
            lastStepTime = Time.time;
            SetKeyTouchTriggers(false);
            SetPadsLit(false);
            PushMidiVisuals();
        }

        public void SetModeActive(bool active)
        {
            modeActive = active;
            SetPadsLit(active);
            if (!active)
            {
                settled = false;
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
            else
            {
                lastStepTime = Time.time;
                Queue();
            }
        }

        public void SetSettled(bool isSettled)
        {
            settled = isSettled;
            SetKeyTouchTriggers(modeActive && settled);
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

        public void PlayKey(int key) => TriggerKey(key, 0.03f);
        public void PlayKeyFromCollision(int key) => TriggerKey(key, 0.085f);

        private void TriggerKey(int key, float minCooldown)
        {
            if (!modeActive || !settled || key < 0 || key >= 25) return;
            float now = Time.time;
            if (keyCooldown != null && now - keyCooldown[key] < minCooldown) return;
            if (keyCooldown != null) keyCooldown[key] = now;

            if (keyAnimator) keyAnimator.Play("Press", key, 0f);
            if (voices != null && voices.Length > 0)
            {
                var src = voices[voice];
                if (src)
                {
                    src.Stop();
                    src.pitch = Mathf.Pow(2f, (key - midiBaseKey) / 12f);
                    src.Play();
                }
                voice = (voice + 1) % voices.Length;
            }
            if (keyGlow != null) keyGlow[key] = 0.28f;
            vuLevel = Mathf.Clamp01(vuLevel * 0.45f + 0.84f);
            lastKeyPlayed = key;
            PushMidiVisuals();
            Queue();
        }

        private void PushMidiVisuals()
        {
            if (!lcd && display) lcd = display.material;
            if (!lcd) return;
            int lo = 0, hi = 0;
            if (keyGlow != null)
            {
                for (int i = 0; i < 25; i++)
                {
                    if (keyGlow[i] > 0f)
                    {
                        if (i < 16) lo |= (1 << i);
                        else hi |= (1 << (i - 16));
                    }
                }
            }
            lcd.SetVector("_NoteMask", new Vector4((float)lo, (float)hi, vuLevel, (float)lastKeyPlayed));
            lcd.SetFloat("_Note", (lo == 0 && hi == 0) ? -1f : (float)lastKeyPlayed);
        }

        private void Queue()
        {
            if (pending) return;
            pending = true;
            SendCustomEventDelayedFrames(nameof(_StepMidi), 1, VRC.Udon.Common.Enums.EventTiming.LateUpdate);
        }

        public void _StepMidi()
        {
            pending = false;
            if (!modeActive) return;
            float dt = Mathf.Clamp(Time.time - lastStepTime, 0.001f, 0.1f);
            lastStepTime = Time.time;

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
            Queue();
        }

        private void CheckVrMidiFingers()
        {
            if (keyLocalMin == null || keyLocalMax == null || keyLocalMin.Length < 25 || !keyboardPivot) return;
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player) || !player.IsUserInVR()) return;

            Vector3 rh = player.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position;
            Vector3 lh = player.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position;
            if ((rh - keyboardPivot.position).sqrMagnitude > 0.36f && (lh - keyboardPivot.position).sqrMagnitude > 0.36f)
            {
                for (int i = 0; i < 25; i++) vrKeyTouched[i] = false;
                return;
            }

            int pCount = 0;
            Vector3 bp;
            bp = player.GetBonePosition(HumanBodyBones.LeftIndexDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightIndexDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftMiddleDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightMiddleDistal);if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftThumbDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightThumbDistal); if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.LeftRingDistal);   if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            bp = player.GetBonePosition(HumanBodyBones.RightRingDistal);  if (bp.sqrMagnitude > 0.0001f) fingerProbes[pCount++] = keyboardPivot.InverseTransformPoint(bp);
            if (pCount == 0)
            {
                fingerProbes[0] = keyboardPivot.InverseTransformPoint(lh);
                fingerProbes[1] = keyboardPivot.InverseTransformPoint(rh);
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
                if (hitNow && !vrKeyTouched[k]) PlayKeyFromCollision(k);
                vrKeyTouched[k] = hitNow;
            }
        }
    }
}
