using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Quest headset Easter egg: bring within 0.16m of head -> immediately return headset home
    /// (never blocking the player's view) -> surround player with 360° VRChat loading dome -> teleport to spawn.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class UnifiedQuestWear : UdonSharpBehaviour
    {
        public VRC_Pickup pickup;
        public UnifiedPickupAnimator pickupHome;
        public GameObject overlay;
        public Transform spawn;

        private bool held;
        private bool worn;
        private float wearTime;
        private Quaternion wearRot = Quaternion.identity;
        private bool queued;

        private void Start()
        {
            if (!pickup) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (!pickupHome) pickupHome = GetComponent<UnifiedPickupAnimator>();
            if (overlay) overlay.SetActive(false);
        }

        public override void OnPickup()
        {
            held = true;
            Queue();
        }

        public override void OnDrop()
        {
            held = false;
        }

        private void Queue()
        {
            if (queued) return;
            queued = true;
            SendCustomEventDelayedFrames(nameof(_Step), 1, EventTiming.LateUpdate);
        }

        public void _Step()
        {
            queued = false;
            if (!gameObject.activeInHierarchy) return;
            var player = Networking.LocalPlayer;
            if (!Utilities.IsValid(player)) return;
            var head = player.GetTrackingData(VRCPlayerApi.TrackingDataType.Head);

            if (!worn && held && Vector3.Distance(head.position, transform.position) < 0.16f)
            {
                worn = true;
                held = false;
                wearTime = Time.time;
                // Keep loading dome level horizontally facing the player's current yaw (authentic VRChat loading screen)
                wearRot = Quaternion.Euler(0f, head.rotation.eulerAngles.y, 0f);
                // Immediately drop & snap the Quest headset back to its resting position so it never appears in front of the player!
                if (pickup) pickup.Drop();
                if (pickupHome) pickupHome.Home();
                if (overlay)
                {
                    overlay.transform.SetPositionAndRotation(head.position, wearRot);
                    overlay.SetActive(true);
                }
            }

            if (worn)
            {
                if (overlay)
                    overlay.transform.SetPositionAndRotation(head.position, wearRot);
                if (Time.time - wearTime > 1.7f)
                {
                    worn = false;
                    if (overlay) overlay.SetActive(false);
                    if (pickupHome) pickupHome.Home();
                    if (spawn) player.TeleportTo(spawn.position, spawn.rotation);
                    return;
                }
            }

            if (held || worn) Queue();
        }
    }
}
