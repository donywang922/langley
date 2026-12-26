using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// VR desk hand-pat sensor for Dragon clicker: drives Animator "Analog" when patted on desk.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedDragonTap : UdonSharpBehaviour
    {
        public Animator animator;
        public UnifiedPickupAnimator pickupAnim;
        private int analogId;
        private bool touched;
        private bool vr;

        private void Start()
        {
            if (!animator) animator = GetComponent<Animator>();
            if (!pickupAnim) pickupAnim = GetComponent<UnifiedPickupAnimator>();
            analogId = Animator.StringToHash("Analog");
            var lp = Networking.LocalPlayer;
            vr = Utilities.IsValid(lp) && lp.IsUserInVR();
            if (vr) SendCustomEventDelayedFrames(nameof(_CheckHand), 1, EventTiming.LateUpdate);
        }

        public void _CheckHand()
        {
            if (!gameObject.activeInHierarchy || !vr) return;
            var lp = Networking.LocalPlayer;
            if (Utilities.IsValid(lp) && (!pickupAnim || !pickupAnim.held))
            {
                Vector3 top = transform.position + transform.up * 0.056f;
                bool contact = Vector3.Dot(transform.up, Vector3.up) > 0.93f &&
                    (Vector3.Distance(top, lp.GetTrackingData(VRCPlayerApi.TrackingDataType.LeftHand).position) < 0.055f ||
                     Vector3.Distance(top, lp.GetTrackingData(VRCPlayerApi.TrackingDataType.RightHand).position) < 0.055f);
                if (contact != touched)
                {
                    touched = contact;
                    if (animator) animator.SetFloat(analogId, contact ? 1f : 0f);
                }
            }
            else if (touched)
            {
                touched = false;
            }
            SendCustomEventDelayedFrames(nameof(_CheckHand), 2, EventTiming.LateUpdate);
        }
    }
}
