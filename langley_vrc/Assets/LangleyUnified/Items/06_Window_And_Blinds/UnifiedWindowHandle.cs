using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley.Unified
{
    /// <summary>
    /// Null-safe window casement handle controller (drops removed legacy oldGlass/oldFrame fields).
    /// Preserves VR YZ-plane PositionConstraint drag, Desktop ray drag, rain low-pass filter, and _Lighting().
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedWindowHandle : UdonSharpBehaviour
    {
        public Transform hinge, lever;
        public BoxCollider grip;
        public Langley.WindowBlinds blinds;
        public GameObject casement;
        public AudioSource rain;
        public AudioLowPassFilter lowPass;
        public ReflectionProbe room;
        public Material enamel;
        public Animator windowAnimator;
        public PositionConstraint vrGripConstraint;

        private const float PlaneX = -0.034f;
        private bool held, dark;
        private float opening;
        private Vector3 previous;
        private int axis;

        private void Start()
        {
            if (casement) casement.SetActive(true);
            _Lighting();
            Apply();
            Align();
        }

        public void _Lighting()
        {
            dark = room && room.intensity < 0.01f;
            if (enamel) enamel.color = dark ? new Color(0.26f, 0.26f, 0.29f) : Color.white;
        }

        private void Align()
        {
            if (!lever) return;
            Vector3 point = lever.position;
            VRCPlayerApi player = Networking.LocalPlayer;
            bool isVR = Utilities.IsValid(player) && player.IsUserInVR();
            if (vrGripConstraint)
            {
                if (isVR)
                {
                    if (!vrGripConstraint.constraintActive)
                    {
                        transform.SetPositionAndRotation(new Vector3(PlaneX, point.y, point.z), Quaternion.identity);
                        vrGripConstraint.constraintActive = true;
                    }
                }
                else
                {
                    if (vrGripConstraint.constraintActive) vrGripConstraint.constraintActive = false;
                }
            }
            if (!isVR)
            {
                // Simple orthographic projection onto PlaneX (drop X axis only, no eye-ray perspective shift)
                point.x = PlaneX;
                if ((point - transform.position).sqrMagnitude > 0.00000025f || transform.rotation != Quaternion.identity)
                    transform.SetPositionAndRotation(point, Quaternion.identity);
            }
            else
            {
                point.x = PlaneX;
            }
            if (grip)
            {
                float blindH = blinds ? blinds.height : 1f;
                bool clear = blindH > 0.31f && point.y + grip.size.y * 0.5f < 0.8125f + blindH;
                if (grip.enabled != clear) grip.enabled = clear;
            }
        }

        public override void OnPickup()
        {
            held = true;
            if (vrGripConstraint) vrGripConstraint.constraintActive = false;
            previous = transform.position;
            axis = 0;
        }

        public override void OnDrop()
        {
            held = false;
            Align();
        }

        public override void PostLateUpdate()
        {
            if (!held)
            {
                if ((grip && grip.enabled) || (blinds && blinds.height > 0.31f)) Align();
                return;
            }

            Vector3 delta = transform.position - previous;
            if (axis == 0)
            {
                if (Mathf.Max(Mathf.Abs(delta.z), Mathf.Abs(delta.x)) < 0.006f) return;
                axis = Mathf.Abs(delta.z) >= Mathf.Abs(delta.x) ? 1 : 2;
            }
            previous = transform.position;
            float target = Mathf.Clamp01(opening - (axis == 1 ? delta.z / 0.20f : delta.x / 0.32f));
            if (target == opening) return;
            opening = target;
            Apply();
        }

        private void Apply()
        {
            if (windowAnimator) windowAnimator.SetFloat("Opening", opening);
            if (lowPass) lowPass.cutoffFrequency = 420f * Mathf.Pow(40f, opening);
            if (rain)
            {
                if (opening == 0f) rain.Stop();
                else if (!rain.isPlaying) rain.Play();
            }
        }
    }
}
