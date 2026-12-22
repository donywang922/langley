using UdonSharp;
using UnityEngine;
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
            SetLighting();
            Apply();
            Align();
        }

        private void SetLighting()
        {
            dark = room.intensity < .01f;
            enamel.color = dark ? new Color(.26f,.26f,.29f) : Color.white;
        }

        private void Align()
        {
            // VR hands can always reach the orthogonal projection. For a desktop
            // pointer intersect the eye-to-lever ray with the same interior plane.
            Vector3 point = lever.position;
            VRCPlayerApi player = Networking.LocalPlayer;
            if (Utilities.IsValid(player) && !player.IsUserInVR())
            {
                Vector3 eye = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head).position;
                if (eye.x > PlaneX)
                    point = Vector3.Lerp(eye, point, (eye.x - PlaneX) / (eye.x - point.x));
            }
            point.x = PlaneX;
            if ((point - transform.position).sqrMagnitude > .00000025f || transform.rotation != Quaternion.identity)
                transform.SetPositionAndRotation(point, Quaternion.identity);
            bool clear = blinds.height > .31f && point.y + grip.size.y * .5f < .8125f + blinds.height;
            if (grip.enabled != clear) grip.enabled = clear;
        }

        public override void OnPickup()
        {
            held = true;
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
            if (dark != (room.intensity < .01f)) SetLighting();
            if (!held)
            {
                if (grip.enabled || blinds.height > .31f) Align();
                return;
            }

            // The freely held pickup is the input only. Lock the dominant horizontal
            // direction per grab so wrist height and diagonal jitter cannot turn the leaf.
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
            hinge.localRotation = Quaternion.Euler(0, -68f * opening, 0);
            lowPass.cutoffFrequency = 420f * Mathf.Pow(40f, opening);
            rain.volume = .5f * Mathf.Sqrt(opening);
            if (opening == 0) rain.Stop();
            else if (!rain.isPlaying) rain.Play();
        }
    }
}
