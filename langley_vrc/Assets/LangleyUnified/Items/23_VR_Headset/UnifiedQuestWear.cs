using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VRC.Udon.Common.Enums;

namespace Langley.Unified
{
    /// <summary>
    /// Quest headset Easter egg: bring within 0.16m of head -> show overlay -> teleport to spawn.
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
        private bool queued;

        private void Start()
        {
            if (!pickup) pickup = (VRC_Pickup)GetComponent(typeof(VRC_Pickup));
            if (!pickupHome) pickupHome = GetComponent<UnifiedPickupAnimator>();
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
                wearTime = Time.time;
                if (pickup) pickup.Drop();
                if (overlay) overlay.SetActive(true);
            }
            if (worn)
            {
                if (overlay)
                    overlay.transform.SetPositionAndRotation(head.position + head.rotation * Vector3.forward * 0.24f, head.rotation);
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
