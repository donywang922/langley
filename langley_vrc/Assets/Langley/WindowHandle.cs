using UdonSharp;
using UnityEngine;
using UnityEngine.Animations;
using VRC.SDKBase;

namespace Langley
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class WindowHandle : UdonSharpBehaviour
    {
        public Transform hinge, lever;
        public BoxCollider grip;
        public WindowBlinds blinds;
        public Renderer oldGlass, oldFrame;
        public GameObject casement;
        public AudioSource rain;
        public AudioLowPassFilter lowPass;
        public ReflectionProbe room;
        public Material enamel;
        public Animator windowAnimator;
        public PositionConstraint vrGripConstraint;

        private const float PlaneX = -.034f;
        private bool held, dark;
        private float opening;
        private Vector3 previous;
        private int axis;

        private void Start()
        {
            oldGlass.enabled = false;
            oldFrame.enabled = false;
            casement.SetActive(true);
            _Lighting();
            Apply();
            Align();
        }

        public void _Lighting()
        {
            dark = room.intensity < .01f;
            enamel.color = dark ? new Color(.26f, .26f, .29f) : Color.white;
        }

        private void Align()
        {
            // VR hands use the YZ PositionConstraint locked to lever at PlaneX.
            // Desktop pointers intersect the eye-to-lever ray with the same plane.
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
                if (Utilities.IsValid(player))
                {
                    Vector3 eye = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
                    if (eye.x > PlaneX)
                        point = Vector3.Lerp(eye, point, (eye.x - PlaneX) / (eye.x - point.x));
                }
                point.x = PlaneX;
                if ((point - transform.position).sqrMagnitude > .00000025f || transform.rotation != Quaternion.identity)
                    transform.SetPositionAndRotation(point, Quaternion.identity);
            }
            else
            {
                point.x = PlaneX;
            }
            bool clear = blinds.height > .31f && point.y + grip.size.y * .5f < .8125f + blinds.height;
            if (grip.enabled != clear) grip.enabled = clear;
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
                if (grip.enabled || blinds.height > .31f) Align();
                return;
            }

            Vector3 delta = transform.position - previous;
            if (axis == 0)
            {
                if (Mathf.Max(Mathf.Abs(delta.z), Mathf.Abs(delta.x)) < .006f) return;
                axis = Mathf.Abs(delta.z) >= Mathf.Abs(delta.x) ? 1 : 2;
            }
            previous = transform.position;
            float target = Mathf.Clamp01(opening - (axis == 1 ? delta.z / .20f : delta.x / .32f));
            if (target == opening) return;
            opening = target;
            Apply();
        }

        private void Apply()
        {
            if (windowAnimator) windowAnimator.SetFloat("Opening", opening);
            if (lowPass) lowPass.cutoffFrequency = 420f * Mathf.Pow(40f, opening);
            if (opening == 0) rain.Stop();
            else if (!rain.isPlaying) rain.Play();
        }
    }
}
